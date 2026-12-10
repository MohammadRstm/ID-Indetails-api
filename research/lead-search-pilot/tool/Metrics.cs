using System.Globalization;
using System.Text;

namespace LeadSearchPilot;

/// <summary>
/// Turns the reviewed labels into the report's tables (results/metrics.md) and the dataset of positives and
/// negatives (results/labels.csv). Approaches are ranked on qualified leads and their cost, never on result counts.
/// </summary>
public static class Metrics
{
    private static readonly (string Name, string[] Hosts)[] Platforms =
    [
        ("Facebook", ["facebook.com", "fb.com"]),
        ("Instagram", ["instagram.com"]),
        ("X", ["x.com", "twitter.com"]),
        ("Reddit", ["reddit.com"]),
        ("LinkedIn", ["linkedin.com"]),
        ("TikTok", ["tiktok.com"]),
    ];

    public static void Write(RunContext ctx)
    {
        var run = ctx.RunName;
        var candidates = Review.ApproachOrder.ToDictionary(a => a, a => JsonLines.Read<Candidate>(ctx.Paths.Candidates(run, a)));
        var leads = JsonLines.Read<Lead>(ctx.Paths.Leads(run));
        var verified = Checks.InFinalSample(ctx);
        var log = JsonLines.Read<LogEntry>(ctx.Paths.Log(run));
        var ledger = File.Exists(ctx.Paths.Ledger) ? Csv.Read(ctx.Paths.Ledger) : [];
        var labels = Review.FinalLabels(Path.Combine(ctx.Paths.Results, "review.csv"));
        var objectives = ctx.Queries.Objectives.ToDictionary(o => o.Id);

        string LabelOf(VerifiedLead v) => labels.TryGetValue(Review.ReviewId(v.Key), out var l) ? l.Label : v.SuggestedLabel;
        var qualified = verified.Where(v => Labels.IsQualified(LabelOf(v))).ToList();
        var approaches = Review.ApproachOrder.Where(a => candidates[a].Count > 0 || log.Any(l => l.Approach == a)).ToList();

        decimal Cost(string approach) => ledger.Where(r => r["approach"] == approach).Sum(r => decimal.Parse(r["usd"], CultureInfo.InvariantCulture));
        var verifyCost = ledger.Where(r => r["approach"] == "verify")
            .GroupBy(r => r["objective"])
            .ToDictionary(g => g.Key, g => g.Sum(r => decimal.Parse(r["usd"], CultureInfo.InvariantCulture)));
        decimal VerifyShare(string approach) => verified.Where(v => v.Approaches.Contains(approach))
            .Sum(v => verifyCost.GetValueOrDefault(v.Key) / v.Approaches.Count);

        var md = new StringBuilder();
        md.AppendLine($"# Lead Search Stage 0: metrics ({run})");
        md.AppendLine();
        md.AppendLine($"Generated {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC. Qualified counts are within the verified sample (up to {ctx.Settings.Verify.PerApproach} leads per approach); the estimate scales precision to everything triage kept.");
        md.AppendLine();

        md.AppendLine("## By approach");
        md.AppendLine();
        md.AppendLine(Table(
            ["Approach", "Objectives run", "Errors", "Median time", "Results", "Unique pages", "Kept by triage", "Verified", "Qualified", "Precision", "Verification rate", "Fabrication rate", "Pooled recall", "Only this approach", "Estimated qualified", "Provider cost", "Cost per qualified lead"],
            approaches.Select(a =>
            {
                // An objective run again (after a failure was fixed) counts once, by its last attempt.
                var runs = log.Where(l => l.Approach == a).GroupBy(l => l.ObjectiveId).Select(g => g.Last()).ToList();
                var mine = verified.Where(v => v.Approaches.Contains(a)).ToList();
                var mineQualified = mine.Where(v => Labels.IsQualified(LabelOf(v))).ToList();
                var supported = mine.Count(v => LabelOf(v) is not (Labels.Unverifiable or Labels.Fabricated));
                var fabricated = mine.Count(v => LabelOf(v) == Labels.Fabricated);
                var kept = leads.Count(l => l.Keep == true && l.Approaches.Contains(a));
                var precision = Ratio(mineQualified.Count, mine.Count);
                var cost = Cost(a);
                var total = cost + VerifyShare(a);
                return new[]
                {
                    a, runs.Count(l => l.Ok).ToString(), runs.Count(l => !l.Ok).ToString(),
                    runs.Count > 0 ? $"{Median(runs.Select(l => l.Ms / 1000.0)):0}s" : "–",
                    candidates[a].Count.ToString(), candidates[a].Select(c => Urls.Canonical(c.Url)).Distinct().Count().ToString(),
                    kept.ToString(), mine.Count.ToString(), mineQualified.Count.ToString(),
                    Percent(precision), Percent(Ratio(supported, mine.Count)), Percent(Ratio(fabricated, mine.Count)),
                    Percent(Ratio(mineQualified.Count, qualified.Count)),
                    mineQualified.Count(v => v.Approaches.Count == 1).ToString(),
                    precision is { } p ? Math.Round(p * kept).ToString(CultureInfo.InvariantCulture) : "–",
                    $"${cost:0.00}",
                    mineQualified.Count > 0 ? $"${total / mineQualified.Count:0.00}" : "–",
                };
            })));

        var idsA = ctx.Settings.ApproachA.Ids.ToHashSet();
        if (idsA.Count > 0) md.Append(OnAsObjectives(idsA, approaches, candidates, leads, verified, ledger, LabelOf));

        md.AppendLine("## By language");
        md.AppendLine();
        md.AppendLine(Breakdown(approaches, verified, LabelOf, v => v.ObjectiveIds.Select(id => objectives.TryGetValue(id, out var o)
            ? (o.Language == "ar" && o.Dialect ? "Arabic (dialect)" : o.Language switch { "ar" => "Arabic", "fr" => "French", _ => "English" })
            : "Company search")));

        md.AppendLine("## By market");
        md.AppendLine();
        md.AppendLine(Breakdown(approaches, verified, LabelOf, v => v.ObjectiveIds.Select(id => objectives.TryGetValue(id, out var o)
            ? ctx.Profile.MarketName(o.Market)
            : "Company search")));

        md.AppendLine("## Social media");
        md.AppendLine();
        md.AppendLine("Results from the 12 social probes, by platform. Reachable = the verifier could fetch the page; genuine = a qualified explicit request.");
        md.AppendLine();
        var socialIds = ctx.Queries.Objectives.Where(o => o.IsSocial).Select(o => o.Id).ToHashSet();
        md.AppendLine(Table(
            ["Platform", .. approaches.Select(a => $"{a} returned"), "Verified", "Reachable", "Genuine requests", "Dated"],
            Platforms.Select(p =>
            {
                bool OnPlatform(string url) => p.Hosts.Any(h => Urls.Host(url) == h || Urls.Host(url).EndsWith("." + h, StringComparison.Ordinal));
                var checkedHere = verified.Where(v => OnPlatform(v.Url) && v.ObjectiveIds.Any(socialIds.Contains)).ToList();
                return new[] { p.Name }
                    .Concat(approaches.Select(a => candidates[a].Count(c => socialIds.Contains(c.ObjectiveId) && OnPlatform(c.Url)).ToString()))
                    .Concat([
                        checkedHere.Count.ToString(), checkedHere.Count(v => v.Fetched).ToString(),
                        checkedHere.Count(v => LabelOf(v) == Labels.QualifiedExplicit).ToString(),
                        checkedHere.Count(v => v.PublishedDate.Length > 0).ToString(),
                    ]).ToArray();
            })));

        md.AppendLine("## Freshness and overlap");
        md.AppendLine();
        var since = DateOnly.Parse(ctx.Queries.SignalsSince, CultureInfo.InvariantCulture);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        md.AppendLine(Table(
            ["Approach", "Qualified with a date", "Median age (days)", "Inside the window", "Duplicates within the approach", .. approaches.Select(a => $"Shared with {a}")],
            approaches.Select(a =>
            {
                var mine = qualified.Where(v => v.Approaches.Contains(a)).ToList();
                var ages = mine.Select(v => DateOnly.TryParse(v.PublishedDate, CultureInfo.InvariantCulture, out var d) ? today.DayNumber - d.DayNumber : (int?)null)
                    .Where(x => x is not null).Select(x => (double)x!.Value).ToList();
                var inside = mine.Count(v => DateOnly.TryParse(v.PublishedDate, CultureInfo.InvariantCulture, out var d) && d >= since);
                return new[]
                {
                    a, ages.Count.ToString(), ages.Count > 0 ? $"{Median(ages):0}" : "–", Percent(Ratio(inside, ages.Count)),
                    (candidates[a].Count - candidates[a].Select(c => Urls.Canonical(c.Url)).Distinct().Count()).ToString(),
                }.Concat(approaches.Select(b => b == a ? "–" : mine.Count(v => v.Approaches.Contains(b)).ToString())).ToArray();
            })));

        var reviewed = labels.Values.Where(l => l.Reviewed).ToList();
        md.AppendLine("## Review");
        md.AppendLine();
        md.AppendLine($"{reviewed.Count} leads reviewed by hand; the verifier's label matched on {reviewed.Count(l => l.Agreed)} ({Percent(Ratio(reviewed.Count(l => l.Agreed), reviewed.Count))}).");
        md.AppendLine();
        md.AppendLine("## Labels");
        md.AppendLine();
        md.AppendLine(Table(["Label", "Leads"], Labels.All.Select(l => new[] { l, verified.Count(v => LabelOf(v) == l).ToString() })));
        md.AppendLine($"Spend recorded in the ledger: Anthropic ${ctx.Ledger.Spent(Provider.Anthropic):0.00}, Exa ${ctx.Ledger.Spent(Provider.Exa):0.00}, total ${ctx.Ledger.TotalSpent:0.00}.");

        Directory.CreateDirectory(ctx.Paths.Results);
        File.WriteAllText(Path.Combine(ctx.Paths.Results, "metrics.md"), md.ToString());

        var rows = new List<string>
        {
            Csv.Line("review_id", "approaches", "objectives", "label", "reviewed", "url", "organisation", "country", "city", "service", "stage", "intent", "published_date", "date_source", "deadline", "score", "evidence"),
        };
        foreach (var v in verified.OrderBy(v => Review.ReviewId(v.Key), StringComparer.Ordinal))
        {
            var id = Review.ReviewId(v.Key);
            rows.Add(Csv.Line(id, string.Join(" ", v.Approaches), string.Join(" ", v.ObjectiveIds), LabelOf(v),
                labels.TryGetValue(id, out var l) && l.Reviewed ? "yes" : "no",
                v.Url, v.Organisation, v.Country, v.City, v.Service, v.Stage, v.Intent, v.PublishedDate, v.DateSource, v.Deadline,
                v.Score.ToString("0.0", CultureInfo.InvariantCulture),
                string.Join(" | ", v.Evidence.Select(e => $"{e.Field}: \"{e.Quote}\""))));
        }

        File.WriteAllLines(Path.Combine(ctx.Paths.Results, "labels.csv"), rows, new UTF8Encoding(true));
        Console.WriteLine($"Wrote results/metrics.md and results/labels.csv ({verified.Count} leads, {qualified.Count} qualified).");
    }

    /// <summary>
    /// A ran on a subset of the objectives, so here it is compared with B and C on those objectives alone: a lead counts
    /// for an approach when that approach found it for one of them, and only their spend on them is counted.
    /// </summary>
    private static string OnAsObjectives(HashSet<string> idsA, List<string> approaches, Dictionary<string, List<Candidate>> candidates,
        List<Lead> leads, List<VerifiedLead> verified, List<Dictionary<string, string>> ledger, Func<VerifiedLead, string> labelOf)
    {
        var compared = approaches.Where(a => a is "A" or "B" or "C").ToList();
        var keys = compared.ToDictionary(a => a, a => candidates[a].Where(c => idsA.Contains(c.ObjectiveId))
            .Select(c => Urls.Canonical(c.Url)).ToHashSet());
        var qualifiedHere = verified.Count(v => Labels.IsQualified(labelOf(v)) && compared.Any(a => keys[a].Contains(v.Key)));

        var md = new StringBuilder();
        md.AppendLine($"## On A's {idsA.Count} objectives");
        md.AppendLine();
        md.AppendLine($"A ran on {idsA.Count} objectives only, so its pooled recall above counts against all of them. Here A, B and C are compared on A's objectives; Websets (D) search for companies, not objectives. B's and C's verified leads are the part of their sample that falls on these objectives, so the counts are small.");
        md.AppendLine();
        md.AppendLine(Table(
            ["Approach", "Results", "Kept by triage", "Verified", "Qualified", "Precision", "Share of qualified", "Provider cost", "Provider cost per qualified lead"],
            compared.Select(a =>
            {
                var mine = verified.Where(v => keys[a].Contains(v.Key)).ToList();
                var mineQualified = mine.Count(v => Labels.IsQualified(labelOf(v)));
                var cost = ledger.Where(r => r["approach"] == a && idsA.Contains(r["objective"]))
                    .Sum(r => decimal.Parse(r["usd"], CultureInfo.InvariantCulture));
                return new[]
                {
                    a, candidates[a].Count(c => idsA.Contains(c.ObjectiveId)).ToString(),
                    leads.Count(l => l.Keep == true && keys[a].Contains(l.Key)).ToString(),
                    mine.Count.ToString(), mineQualified.ToString(), Percent(Ratio(mineQualified, mine.Count)),
                    Percent(Ratio(mineQualified, qualifiedHere)), $"${cost:0.00}",
                    mineQualified > 0 ? $"${cost / mineQualified:0.00}" : "–",
                };
            })));
        return md.ToString();
    }

    private static string Breakdown(List<string> approaches, List<VerifiedLead> verified, Func<VerifiedLead, string> labelOf, Func<VerifiedLead, IEnumerable<string>> groupsOf)
    {
        var groups = verified.SelectMany(groupsOf).Distinct().Order().ToList();
        return Table(
            ["Group", .. approaches.Select(a => $"{a} qualified / verified")],
            groups.Select(g => new[] { g }.Concat(approaches.Select(a =>
            {
                var here = verified.Where(v => v.Approaches.Contains(a) && groupsOf(v).Contains(g)).ToList();
                return $"{here.Count(v => Labels.IsQualified(labelOf(v)))} / {here.Count}";
            })).ToArray()));
    }

    public static string Table(IReadOnlyList<string> headers, IEnumerable<string[]> rows)
    {
        var text = new StringBuilder();
        text.AppendLine("| " + string.Join(" | ", headers) + " |");
        text.AppendLine("|" + string.Concat(headers.Select(_ => "---|")));
        foreach (var row in rows) text.AppendLine("| " + string.Join(" | ", row.Select(c => c.Replace("|", "/"))) + " |");
        return text.ToString();
    }

    public static double? Ratio(int part, int whole) => whole == 0 ? null : (double)part / whole;

    public static string Percent(double? ratio) => ratio is { } r ? $"{r * 100:0}%" : "–";

    public static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToList();
        if (sorted.Count == 0) return 0;
        var mid = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }
}
