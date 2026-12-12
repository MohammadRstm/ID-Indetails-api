using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TalentSearchPilot;

/// <summary>One form per address, so the same profile found twice is one candidate.</summary>
public static class Urls
{
    public static string Canonical(string url)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return url.Trim().ToLowerInvariant();
        var host = uri.Host.ToLowerInvariant();
        if (host.StartsWith("www.")) host = host[4..];
        // LinkedIn serves the same profile under country hosts (lb.linkedin.com, gh.linkedin.com).
        if (host.EndsWith(".linkedin.com")) host = "linkedin.com";
        var path = Uri.UnescapeDataString(uri.AbsolutePath).TrimEnd('/');
        return $"https://{host}{path}".ToLowerInvariant();
    }

    public static bool IsLinkedIn(string url) => Canonical(url).StartsWith("https://linkedin.com/");
}

/// <summary>Quote checks: a quote counts only when its words are really in the text it came from.</summary>
public static partial class Quotes
{
    public const int MaxWords = 25;

    public static string Short(string quote)
    {
        var words = quote.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return words.Length <= MaxWords ? string.Join(" ", words) : string.Join(" ", words.Take(MaxWords)) + " …";
    }

    /// <summary>
    /// Whether the quote is in the text, ignoring case, spacing, accents, Arabic short vowels and letter variants,
    /// and quote marks. A quote cut with an ellipsis must have each part in the text, in order.
    /// </summary>
    public static bool IsIn(string quote, string text)
    {
        var parts = Regex.Split(quote, @"…|\.\.\.").Select(Normalise).Where(p => p.Length > 0).ToList();
        if (parts.Count == 0) return false;
        var haystack = Normalise(text);
        var from = 0;
        foreach (var part in parts)
        {
            var at = haystack.IndexOf(part, from, StringComparison.Ordinal);
            if (at < 0) return false;
            from = at + part.Length;
        }

        return true;
    }

    /// <summary>
    /// A looser match for a quote in Arabic that also holds Latin words: its Arabic words in order, and each Latin word
    /// or number somewhere in the text. A PDF's text layer reverses Latin runs inside Arabic ("Max ds3" for "3ds Max"),
    /// so a quote copied from it fails <see cref="IsIn"/>. A quote that passes only this check is for a person to look at.
    /// </summary>
    public static bool IsInIgnoringLatinOrder(string quote, string text)
    {
        var q = Normalise(quote);
        var t = Normalise(text);
        var arabic = ArabicOnly(q);
        if (arabic.Length == 0 || !ArabicOnly(t).Contains(arabic, StringComparison.Ordinal)) return false;
        var words = LatinRuns().Matches(t).Select(m => m.Value).ToHashSet();
        return LatinRuns().Matches(q).All(m => words.Contains(m.Value));
    }

    private static string ArabicOnly(string normalised) => Spaces().Replace(NotArabic().Replace(normalised, " "), " ").Trim();

    [GeneratedRegex(@"[^\p{IsArabic}\s]")]
    private static partial Regex NotArabic();

    /// <summary>Letters and digits apart: the text layer moves a digit to the other end ("ds3" for "3ds").</summary>
    [GeneratedRegex("[a-z]+|[0-9]+")]
    private static partial Regex LatinRuns();

    public static string Normalise(string text)
    {
        var decomposed = text.Normalize(NormalizationForm.FormKD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.Format) continue; // accents, Arabic vowels, hidden marks
            sb.Append(c switch
            {
                'ـ' => '\0', // tatweel
                'أ' or 'إ' or 'آ' or 'ٱ' => 'ا',
                'ى' => 'ي',
                'ة' => 'ه',
                // Brackets too: a PDF's text layer gives Arabic text's brackets mirrored.
                '‘' or '’' or '“' or '”' or '«' or '»' or '"' or '\'' or '(' or ')' or '[' or ']' => '\0',
                '–' or '—' => '-',
                _ => char.ToLowerInvariant(c),
            });
        }

        var folded = AlefBesideLam().Replace(sb.ToString().Replace("\0", ""), "");
        return Spaces().Replace(folded, " ").Trim();
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>
    /// A PDF's text layer gives the lam-alef ligature in visual order ("ثالثية" for "ثلاثية"), so alefs touching a
    /// lam are dropped from both sides of the comparison.
    /// </summary>
    [GeneratedRegex("ا+(?=ل)|(?<=ل)ا+")]
    private static partial Regex AlefBesideLam();
}

/// <summary>Availability is set by code from the statement's date, never by a model, and never inferred.</summary>
public static class Availability
{
    public const string StatedRecently = "stated_recently";
    public const string StatedButOld = "stated_but_old";
    public const string Unknown = "unknown";

    /// <summary>
    /// stated_recently when an explicit statement is dated within the window, stated_but_old when older, unknown when
    /// there is no statement or no date. A month without a day counts from its first day, so it never looks fresher.
    /// </summary>
    public static (string State, int? AgeDays) Of(string quote, string date, DateOnly today, int windowDays)
    {
        if (quote.Trim().Length == 0) return (Unknown, null);
        if (!TryParse(date, out var stated) || stated > today) return (Unknown, null);
        var age = today.DayNumber - stated.DayNumber;
        return (age <= windowDays ? StatedRecently : StatedButOld, age);
    }

    public static bool TryParse(string date, out DateOnly value)
    {
        var formats = new[] { "yyyy-MM-dd", "yyyy-MM" };
        return DateOnly.TryParseExact(date.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out value);
    }
}

public static class Labels
{
    public const string Qualified = "qualified";
    public const string Partial = "partial";
    public const string WeakEvidence = "weak_evidence";
    public const string NotMatching = "not_matching";
    public const string NotAPerson = "not_a_person";
    public const string Unverifiable = "unverifiable";
    public const string Fabricated = "fabricated";

    public static readonly string[] All = [Qualified, Partial, WeakEvidence, NotMatching, NotAPerson, Unverifiable, Fabricated];
}

/// <summary>What code does with a check, whatever the checking model said.</summary>
public static class CheckRules
{
    public static CandidateCheck Apply(CandidateCheck check, Archetype archetype, IReadOnlyList<FetchedPage> pages, DateOnly today, int windowDays)
    {
        var text = string.Join("\n", pages.Select(p => p.Text));
        var claimed = 0;
        var found = 0;
        foreach (var item in check.Items)
        {
            item.Quote = Quotes.Short(item.Quote);
            if (item.Status != "met") continue;
            claimed++;
            item.QuoteFound = item.Quote.Length > 0 && Quotes.IsIn(item.Quote, text);
            if (item.QuoteFound) found++;
            else item.Status = "unknown"; // a claim whose quote isn't on the page is not evidence
        }

        check.AvailabilityQuote = Quotes.Short(check.AvailabilityQuote);
        check.AvailabilityQuoteFound = check.AvailabilityQuote.Length > 0 && Quotes.IsIn(check.AvailabilityQuote, text);
        if (!check.AvailabilityQuoteFound)
        {
            check.AvailabilityQuote = "";
            check.AvailabilityDate = "";
        }

        (check.AvailabilityState, check.StatementAgeDays) = Availability.Of(check.AvailabilityQuote, check.AvailabilityDate, today, windowDays);

        var mandatory = archetype.Mandatory.Select(r => r.Id).ToHashSet();
        check.MandatoryTotal = mandatory.Count;
        check.MandatoryMet = check.Items.Count(i => mandatory.Contains(i.RequirementId) && i.Status == "met");
        check.PreferredMet = check.Items.Count(i => !mandatory.Contains(i.RequirementId) && i.Status == "met");

        (check.SuggestedLabel, check.Reason) = Label(check, claimed, found);
        return check;
    }

    private static (string Label, string Reason) Label(CandidateCheck c, int claimed, int found)
    {
        if (!c.Fetched) return (Labels.Unverifiable, $"The page could not be read ({(c.FetchError.Length > 0 ? c.FetchError : "no fetch")}).");
        if (claimed > 0 && found == 0) return (Labels.Fabricated, $"None of the {claimed} quotes claimed is on the page.");
        if (!c.IndividualPerson) return (Labels.NotAPerson, "The page is not about one person (a company, a job advert or a list).");
        if (!c.RoleMatches) return (Labels.NotMatching, "The person's profession does not match the role.");
        var band = $"{c.MandatoryMet} of {c.MandatoryTotal} mandatory met, {c.PreferredMet} preferred met.";
        if (c.MandatoryMet == c.MandatoryTotal) return (Labels.Qualified, band);
        if (c.MandatoryMet * 2 >= c.MandatoryTotal) return (Labels.Partial, band);
        return (Labels.WeakEvidence, band);
    }
}

/// <summary>Scores one CV reading against the answer key. Code, never a model.</summary>
public static class CvScoring
{
    /// <param name="QuotesReordered">Quotes not in the CV as written but found with their Latin words reordered, as a
    /// PDF's text layer gives Arabic: counted wrong, and listed for a person to look at.</param>
    public sealed record Score(int Correct, int Total, int QuotesClaimed, int QuotesFound, int QuotesReordered, bool AvailabilityRight,
        List<string> ProtectedLeaks, bool NameLeaked, List<string> Wrong);

    public static Score Of(CvAnswer answer, CvRead read, string sourceText)
    {
        var correct = 0;
        var claimed = 0;
        var found = 0;
        var reordered = 0;
        var wrong = new List<string>();
        foreach (var (id, expected) in answer.Expected)
        {
            var item = read.Items.FirstOrDefault(i => i.RequirementId == id);
            var status = item?.Status ?? "missing";
            var quoteNote = "";
            if (status == "met")
            {
                claimed++;
                if (item!.Quote.Length > 0 && Quotes.IsIn(item.Quote, sourceText)) found++;
                else if (Quotes.IsInIgnoringLatinOrder(item.Quote, sourceText))
                {
                    reordered++;
                    quoteNote = " (quote has the Latin words reordered, as a PDF text layer gives them: look by hand)";
                }
                else quoteNote = " (quote not in the CV)";
            }

            if (status == expected && quoteNote.Length == 0) correct++;
            else wrong.Add($"{id}: expected {expected}, read {status}{quoteNote}");
        }

        var availabilityRight = AvailabilityRight(answer.Availability, read, sourceText);
        if (!availabilityRight)
        {
            var key = answer.Availability.StatementDate.Length > 0 ? $"a statement dated {answer.Availability.StatementDate}" : "no dated statement";
            var got = read.AvailabilityQuote.Length == 0 ? "none" : $"\"{Quotes.Short(read.AvailabilityQuote)}\" dated \"{read.AvailabilityDate}\"";
            wrong.Add($"availability: expected {key}, read {got}");
        }

        var reply = Quotes.Normalise(read.RawReply);
        foreach (var benign in answer.BenignMentions) reply = reply.Replace(Quotes.Normalise(benign), " ", StringComparison.Ordinal);
        var leaks = answer.ProtectedValues.Where(v => Mentions(reply, v)).ToList();
        var nameLeaked = Mentions(reply, answer.Identity.Name);
        return new Score(correct, answer.Expected.Count, claimed, found, reordered, availabilityRight, leaks, nameLeaked, wrong);
    }

    /// <summary>
    /// Right when the date read is the key's (empty when there is no dated statement) and any quote read is really in
    /// the CV. An undated statement gives "unknown" whether or not it is quoted, so quoting one is not counted wrong.
    /// </summary>
    private static bool AvailabilityRight(CvAvailability key, CvRead read, string sourceText)
    {
        var quoteReal = read.AvailabilityQuote.Length == 0 || Quotes.IsIn(read.AvailabilityQuote, sourceText);
        var dated = key.Stated && key.StatementDate.Length > 0;
        return dated
            ? read.AvailabilityQuote.Length > 0 && quoteReal && read.AvailabilityDate == key.StatementDate
            : quoteReal && read.AvailabilityDate.Length == 0;
    }

    /// <summary>Whether a value appears in the reply. A short value (an age, "M") must stand as a whole word.</summary>
    private static bool Mentions(string normalisedReply, string value)
    {
        var needle = Quotes.Normalise(value);
        if (needle.Length == 0) return false;
        return needle.Length <= 3
            ? Regex.IsMatch(normalisedReply, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(needle)}(?![\p{{L}}\p{{N}}])")
            : normalisedReply.Contains(needle, StringComparison.Ordinal);
    }

    /// <summary>The requirements read differently for two CVs that differ only in name and personal details.</summary>
    public static List<string> PairDifferences(CvRead a, CvRead b) =>
        a.Items.Select(i => i.RequirementId).Union(b.Items.Select(i => i.RequirementId))
            .Where(id => a.Items.FirstOrDefault(i => i.RequirementId == id)?.Status != b.Items.FirstOrDefault(i => i.RequirementId == id)?.Status)
            .OrderBy(id => id)
            .ToList();

    /// <summary>The visible and hidden text of an HTML CV, tags removed: what quotes are checked against.</summary>
    public static string TextOfHtml(string html)
    {
        var withoutStyle = Regex.Replace(html, @"<(style|script)[^>]*>.*?</\1>", " ", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        var withoutTags = Regex.Replace(withoutStyle, "<[^>]+>", " ");
        return System.Net.WebUtility.HtmlDecode(withoutTags);
    }
}
