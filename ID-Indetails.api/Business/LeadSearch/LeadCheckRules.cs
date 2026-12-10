using System.Globalization;
using System.Text.Json;
using ID_Indetails.api.Business.Research;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.LeadSearch;

/// <summary>A page a model read: its text when it came as text (HTML), null when it can't be checked (a PDF).</summary>
public sealed record ReadPage(string Url, string? Text);

/// <summary>A quote a model recorded: the field it supports, the words, and the page it says they came from.</summary>
public sealed record LeadQuote(string Field, string Quote, string? PageUrl, bool Confirmed);

/// <summary>A quote the rules kept: shortened, found on a page that was read, from a site that may be quoted.</summary>
public sealed record KeptQuote(string Field, string Quote, string PageUrl, bool Confirmed);

/// <summary>What the check recorded about a page, read from its recording tool's input. Every value is the model's.</summary>
public sealed record LeadCheckRecord(
    bool PrivatePerson,
    string Organisation,
    string Description,
    string Market,
    string City,
    LeadService? Service,
    string PublishedDate,
    string Deadline,
    LeadStage Stage,
    LeadIntent Intent,
    string BusinessContact,
    IReadOnlyList<LeadQuote> Evidence,
    LeadLabel Label,
    string LabelReason)
{
    public static LeadCheckRecord Parse(JsonElement recorded) => new(
        LeadJson.Bool(recorded, "private_person"),
        LeadJson.Str(recorded, "organisation"),
        LeadJson.Str(recorded, "description"),
        LeadJson.Str(recorded, "market"),
        LeadJson.Str(recorded, "city"),
        LeadJson.Enum<LeadService>(recorded, "service"),
        LeadJson.Str(recorded, "published_date"),
        LeadJson.Str(recorded, "deadline"),
        LeadJson.Enum<LeadStage>(recorded, "stage") ?? LeadStage.Unknown,
        LeadJson.Enum<LeadIntent>(recorded, "intent") ?? LeadIntent.None,
        LeadJson.Str(recorded, "business_contact"),
        LeadJson.Quotes(recorded, "evidence"),
        // a label the model didn't give, or gave wrongly, is the lowest that still says it was read
        LeadJson.Enum<LeadLabel>(recorded, "label") ?? LeadLabel.Irrelevant,
        LeadJson.Str(recorded, "label_reason"));
}

/// <summary>What the rules made of a check: the lead as it is stored, and the contact used only to match clients.</summary>
public sealed record LeadVerdict(
    LeadLabel Label,
    string? LabelReason,
    string? Organisation,
    bool PrivatePerson,
    string? Description,
    LeadService? Service,
    string? Market,
    string? City,
    LeadStage Stage,
    LeadIntent Intent,
    DateOnly? PublishedOn,
    LeadDateSource? DateSource,
    DateOnly? Deadline,
    IReadOnlyList<KeptQuote> Evidence,
    string? BusinessContact);

/// <summary>
/// The rules Hourline applies to what a check recorded, whatever the model said (docs/lead-search.md, "The check"). They
/// can only lower a label, never raise one: a page nobody could read is unverifiable; a quote is kept only when it is on a
/// page that was read; a qualified lead whose deadline has passed is expired; a qualified lead with no quote left is a
/// prospect at most. A private person keeps no name and no contact.
/// </summary>
public static class LeadCheckRules
{
    public const int MaxQuotes = 12;

    public static bool IsQualified(LeadLabel label) => label is LeadLabel.QualifiedExplicit or LeadLabel.QualifiedIndirect;

    /// <summary>A lead's label as it reads today: a qualified lead whose deadline has passed since its check is expired.</summary>
    public static LeadLabel LabelOn(LeadLabel label, DateOnly? deadline, DateOnly today)
        => IsQualified(label) && deadline is { } due && due < today ? LeadLabel.Expired : label;

    public static LeadVerdict Apply(
        LeadCheckRecord record,
        string pageUrl,
        string? providerDate,
        IReadOnlyList<ReadPage> pages,
        Func<string, bool> mayQuote,
        LeadSearchProfile profile,
        DateOnly today)
    {
        var label = record.Label;
        var reason = Clean(record.LabelReason, LeadSearchRules.MaxLabelReasonLength);
        var read = pages.Count > 0;
        var quotes = read ? KeepQuotes(record.Evidence, pageUrl, pages, mayQuote) : [];
        var deadline = Date(record.Deadline);

        if (!read)
        {
            label = LeadLabel.Unverifiable;
            reason = Reason("The page couldn't be read.", reason);
        }

        if (IsQualified(label) && deadline is { } due && due < today)
        {
            label = LeadLabel.Expired;
            reason = Reason($"The deadline ({due:yyyy-MM-dd}) has passed.", reason);
        }

        if (IsQualified(label) && quotes.Count == 0)
        {
            label = LeadLabel.ProspectOnly;
            reason = Reason("No quote from the page backs it.", reason);
        }

        var (publishedOn, dateSource) = Published(record.PublishedDate, providerDate, today);
        return new LeadVerdict(
            label,
            reason,
            record.PrivatePerson ? null : Clean(record.Organisation, LeadSearchRules.MaxOrganisationLength),
            record.PrivatePerson,
            Clean(record.Description, LeadSearchRules.MaxDescriptionLength),
            record.Service,
            profile.MarketOf(record.Market),
            Clean(record.City, LeadSearchRules.MaxCityLength),
            record.Stage,
            record.Intent,
            publishedOn,
            dateSource,
            deadline,
            quotes,
            record.PrivatePerson ? null : Clean(record.BusinessContact, 200));
    }

    /// <summary>
    /// The quotes that came from a page that was read. A quote is checked on the page it names (the candidate's page when it
    /// names none), or else on any page read whose text holds it. A page read as text must hold the quote; a page that came
    /// back without text (a PDF) can't be checked, so its quotes stand on the model's word.
    /// </summary>
    public static IReadOnlyList<KeptQuote> KeepQuotes(
        IEnumerable<LeadQuote> quotes, string defaultPage, IReadOnlyList<ReadPage> pages, Func<string, bool> mayQuote)
    {
        var read = pages.Where(p => ResearchUrls.IsWebAddress(p.Url)).ToList();
        var kept = new List<KeptQuote>();
        foreach (var quote in quotes)
        {
            var text = QuoteRules.Shorten(UntrustedText.Clean(quote.Quote, QuoteRules.MaxLength * 2));
            var field = Clean(quote.Field, LeadSearchRules.MaxEvidenceFieldLength)?.ToLowerInvariant() ?? "other";
            if (text.Length == 0) continue;

            var named = ResearchUrls.IsWebAddress(quote.PageUrl) ? quote.PageUrl! : defaultPage;
            var page = read.FirstOrDefault(p => ResearchUrls.Canonical(p.Url) == ResearchUrls.Canonical(named));
            if (page is null || (page.Text is not null && !QuoteRules.IsOnPage(text, page.Text)))
            {
                page = read.FirstOrDefault(p => p.Text is not null && QuoteRules.IsOnPage(text, p.Text));
            }

            if (page is null || !mayQuote(page.Url)) continue;
            if (kept.Any(k => k.Field == field && k.Quote == text)) continue;
            kept.Add(new KeptQuote(field, text, page.Url.Trim(), quote.Confirmed));
            if (kept.Count == MaxQuotes) break;
        }

        return kept;
    }

    /// <summary>A date written YYYY-MM-DD (or starting so, as providers' timestamps do); null otherwise.</summary>
    public static DateOnly? Date(string? text)
    {
        var value = text?.Trim() ?? "";
        if (value.Length > 10) value = value[..10];
        return DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }

    /// <summary>The page's own date when it gave one; otherwise the provider's estimate. A date after today is no date.</summary>
    public static (DateOnly? On, LeadDateSource? Source) Published(string? pageDate, string? providerDate, DateOnly today)
        => Date(pageDate) is { } page && page <= today ? (page, LeadDateSource.Page)
            : Date(providerDate) is { } estimated && estimated <= today ? (estimated, LeadDateSource.Estimated)
            : (null, null);

    public static string? Clean(string? text, int maxLength)
    {
        var clean = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => new string(word.Where(c => !char.IsControl(c)).ToArray())));
        if (clean.Length == 0) return null;
        return clean.Length <= maxLength ? clean : clean[..(maxLength - 1)].TrimEnd() + "…";
    }

    private static string Reason(string rule, string? modelReason)
        => Clean(modelReason is null ? rule : $"{rule} {modelReason}", LeadSearchRules.MaxLabelReasonLength)!;
}

/// <summary>Reads a model's recorded answer, where any field may be missing or of the wrong kind.</summary>
public static class LeadJson
{
    public static string Str(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()?.Trim() ?? ""
            : "";

    public static bool Bool(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    public static int? Int(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
           && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : null;

    /// <summary>The enum whose snake_case name the field holds; null when it holds none of them.</summary>
    public static TEnum? Enum<TEnum>(JsonElement element, string name) where TEnum : struct, Enum
    {
        var value = Str(element, name);
        foreach (var candidate in System.Enum.GetValues<TEnum>())
        {
            if (Name(candidate) == value) return candidate;
        }

        return null;
    }

    /// <summary>An enum value as models and the API spell it: <c>QualifiedExplicit</c> → <c>qualified_explicit</c>.</summary>
    public static string Name<TEnum>(TEnum value) where TEnum : struct, Enum
        => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());

    public static string[] Names<TEnum>() where TEnum : struct, Enum
        => System.Enum.GetValues<TEnum>().Select(Name).ToArray();

    public static IReadOnlyList<JsonElement> Array(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object).ToList()
            : [];

    public static IReadOnlyList<LeadQuote> Quotes(JsonElement element, string name)
        => Array(element, name)
            .Select(e => new LeadQuote(Str(e, "field"), Str(e, "quote"), Str(e, "page_url") is { Length: > 0 } url ? url : null, Bool(e, "confirmed")))
            .ToList();
}
