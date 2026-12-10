using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace LeadSearchPilot;

/// <summary>The client check, the blind review sheet, and the metrics for the report.</summary>
public static class Review
{
    public static readonly string[] ApproachOrder = ["A", "B", "C", "C-high", "D"];

    private static readonly string[] SheetColumns =
    [
        "review_id", "url", "organisation", "country", "city", "service", "stage", "intent", "published_date", "date_source",
        "deadline", "business_contact", "already_client", "score", "suggested_label", "label_reason", "evidence", "must_review",
        "your_label", "your_note",
    ];

    public static void Match(RunContext ctx)
    {
        var verified = JsonLines.Read<VerifiedLead>(ctx.Paths.Verified(ctx.RunName));
        if (!File.Exists(ctx.Paths.Clients))
        {
            Console.WriteLine($"No client list at {ctx.Paths.Clients}: every lead stays \"not checked\".");
            return;
        }

        var matcher = ClientMatcher.Load(ctx.Paths.Clients);
        foreach (var v in verified) v.ClientMatch = matcher.Match(v.Organisation, v.Url, v.BusinessContact);
        JsonLines.Write(ctx.Paths.Verified(ctx.RunName), verified);
        Console.WriteLine(string.Join(", ", verified.GroupBy(v => v.ClientMatch).Select(g => $"{g.Count()} {g.Key}")));
    }

    public static string ReviewId(string key) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..8];

    /// <summary>
    /// results/review.csv: every verified lead, without saying which approach found it. All qualified and fabricated
    /// leads must be reviewed, plus 40 others at random. Labels already typed in are kept when the sheet is rebuilt.
    /// </summary>
    public static void Sheet(RunContext ctx)
    {
        var verified = Checks.InFinalSample(ctx);
        var path = Path.Combine(ctx.Paths.Results, "review.csv");
        var existing = File.Exists(path) ? Csv.Read(path).ToDictionary(r => r["review_id"]) : [];

        var random = new Random(ctx.Settings.Verify.Seed);
        var others = verified.Where(v => !MustReview(v.SuggestedLabel)).OrderBy(v => v.Key, StringComparer.Ordinal).OrderBy(_ => random.Next()).Take(40).Select(v => v.Key).ToHashSet();

        var lines = new List<string> { Csv.Line(SheetColumns) };
        var map = new List<string> { Csv.Line("review_id", "key", "approaches", "objectives") };
        foreach (var v in verified.OrderBy(v => ReviewId(v.Key), StringComparer.Ordinal))
        {
            var id = ReviewId(v.Key);
            var old = existing.GetValueOrDefault(id);
            lines.Add(Csv.Line(
                id, v.Url, v.Organisation, v.Country, v.City, v.Service, v.Stage, v.Intent, v.PublishedDate, v.DateSource,
                v.Deadline, v.BusinessContact, v.ClientMatch, v.Score.ToString("0.0", CultureInfo.InvariantCulture),
                v.SuggestedLabel, v.LabelReason,
                string.Join(" | ", v.Evidence.Select(e => $"{e.Field}: \"{e.Quote}\" ({(e.Confirmed ? "confirmed" : "inferred")})")),
                MustReview(v.SuggestedLabel) || others.Contains(v.Key) ? "yes" : "no",
                old?.GetValueOrDefault("your_label") ?? "", old?.GetValueOrDefault("your_note") ?? ""));
            map.Add(Csv.Line(id, v.Key, string.Join(" ", v.Approaches), string.Join(" ", v.ObjectiveIds)));
        }

        Directory.CreateDirectory(ctx.Paths.Results);
        File.WriteAllLines(path, lines, new UTF8Encoding(true));
        File.WriteAllLines(ctx.Paths.BlindMap(ctx.RunName), map, Encoding.UTF8);
        Console.WriteLine($"{verified.Count} leads in {path}; {lines.Skip(1).Count(l => l.Contains(",yes,"))} marked for review.");
    }

    private static bool MustReview(string label) => Labels.IsQualified(label) || label == Labels.Fabricated;

    /// <summary>The final label: yours where you gave one, otherwise the verifier's.</summary>
    public static Dictionary<string, (string Label, bool Reviewed, bool Agreed)> FinalLabels(string reviewPath)
    {
        var labels = new Dictionary<string, (string, bool, bool)>();
        if (!File.Exists(reviewPath)) return labels;
        foreach (var row in Csv.Read(reviewPath))
        {
            var yours = row.GetValueOrDefault("your_label", "").Trim().ToLowerInvariant().Replace(' ', '_');
            var suggested = row.GetValueOrDefault("suggested_label", "");
            var reviewed = Labels.All.Contains(yours);
            labels[row["review_id"]] = (reviewed ? yours : suggested, reviewed, !reviewed || yours == suggested);
        }

        return labels;
    }
}
