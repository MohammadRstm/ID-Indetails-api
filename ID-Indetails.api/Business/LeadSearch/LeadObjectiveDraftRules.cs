using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;

namespace ID_Indetails.api.Business.LeadSearch;

/// <summary>One of the profile's market and language pairs, and how many active objectives search it.</summary>
public sealed record LeadPairCount(string Market, string Language, int Active)
{
    /// <summary>Thin enough for drafting to fill first: no active objective, or one.</summary>
    public bool Gap => Active <= LeadObjectiveDraftRules.GapAtMost;
}

/// <summary>One objective as Claude drafted it, before the rules decide whether it may be added.</summary>
public sealed record LeadObjectiveDraft(
    string Market,
    string Language,
    bool Dialect,
    string? City,
    string Category,
    LeadObjectiveWindow Window,
    LeadIntent Intent,
    string Brief,
    IReadOnlyList<string> Queries);

/// <summary>
/// Drafting objectives from the profile (docs/lead-search.md, "Drafting objectives"). What Claude drafts is untrusted:
/// each draft passes the rules a hand-made objective passes or is dropped, never cut to fit; a draft repeating a query an
/// objective or an earlier draft already has is dropped; and the codes are Hourline's.
/// </summary>
public static partial class LeadObjectiveDraftRules
{
    public const int GapAtMost = 1;

    /// <summary>The most drafts one request for a single market and language may ask for.</summary>
    public const int MaxForPair = 5;

    /// <summary>The most drafts one request for the gaps adds.</summary>
    public const int MaxForGaps = 12;

    /// <summary>Every market and language of the profile, in its order, with its number of active objectives.</summary>
    public static IReadOnlyList<LeadPairCount> Pairs(LeadSearchProfile profile, IReadOnlyList<LeadObjective> objectives)
        => profile.Markets
            .SelectMany(m => m.Languages.Select(l =>
                new LeadPairCount(m.Code, l, objectives.Count(o => o.Active && o.Market == m.Code && o.Language == l))))
            .ToList();

    /// <summary>The pairs drafting fills first: none active before one active, each in the profile's order.</summary>
    public static IReadOnlyList<LeadPairCount> Gaps(IReadOnlyList<LeadPairCount> pairs)
        => pairs.Where(p => p.Gap).OrderBy(p => p.Active).ToList();

    /// <summary>The drafts in Claude's answer. An item missing a field, or with a window or intent it can't have, is left out.</summary>
    public static IReadOnlyList<LeadObjectiveDraft> Read(JsonElement? answer)
    {
        if (answer is not { } reply) return [];
        var drafts = new List<LeadObjectiveDraft>();
        foreach (var item in LeadJson.Array(reply, "objectives"))
        {
            if (LeadJson.Enum<LeadObjectiveWindow>(item, "window") is not { } window
                || LeadJson.Enum<LeadIntent>(item, "intent") is not { } intent || intent == LeadIntent.None)
            {
                continue;
            }

            drafts.Add(new LeadObjectiveDraft(
                LeadJson.Str(item, "market").ToUpperInvariant(),
                LeadJson.Str(item, "language").ToLowerInvariant(),
                LeadJson.Bool(item, "dialect"),
                LeadJson.Str(item, "city") is { Length: > 0 } city ? city : null,
                LeadJson.Str(item, "category"),
                window,
                intent,
                LeadJson.Str(item, "brief"),
                Strings(item, "queries")));
        }

        return drafts;
    }

    /// <summary>
    /// The drafts that may be added, at most <paramref name="max"/>, in Claude's order. Each is in one of the profile's
    /// pairs (the one asked for, when one was), within the form's limits, and repeats no query that an objective or an
    /// earlier draft has, ignoring case and spacing. Its text is trimmed and its queries' repeats dropped, as the form does;
    /// dialect is kept only on Arabic.
    /// </summary>
    public static IReadOnlyList<LeadObjectiveDraft> Keep(
        IReadOnlyList<LeadObjectiveDraft> drafts,
        LeadSearchProfile profile,
        IReadOnlyList<LeadObjective> objectives,
        string? market,
        string? language,
        int max)
    {
        var seen = objectives.SelectMany(o => LeadObjectiveRules.Queries(o.Queries)).Select(QueryKey).ToHashSet();
        var kept = new List<LeadObjectiveDraft>();
        foreach (var raw in drafts)
        {
            if (kept.Count >= max) break;
            var draft = raw with
            {
                Dialect = raw.Dialect && raw.Language == "ar",
                City = string.IsNullOrWhiteSpace(raw.City) ? null : raw.City.Trim(),
                Category = raw.Category.Trim(),
                Brief = raw.Brief.Trim(),
                Queries = raw.Queries.Select(q => q.Trim()).Where(q => q.Length > 0).Distinct().ToList(),
            };
            if (!Fits(draft, profile, market, language)) continue;

            var keys = draft.Queries.Select(QueryKey).ToList();
            if (keys.Any(seen.Contains)) continue;
            seen.UnionWith(keys);
            kept.Add(draft);
        }

        return kept;
    }

    /// <summary>
    /// The codes for drafts in these languages, in order: each language's series (<c>AR-</c>, <c>EN-</c>, <c>FR-</c>)
    /// carries on from its highest number, two digits at least, skipping any code already taken.
    /// </summary>
    public static IReadOnlyList<string> Codes(IReadOnlyCollection<string> taken, IReadOnlyList<string> languages)
    {
        var takenSet = taken.Select(c => c.ToUpperInvariant()).ToHashSet();
        var next = new Dictionary<string, int>();
        var codes = new List<string>();
        foreach (var language in languages)
        {
            var prefix = language.ToUpperInvariant();
            var number = next.TryGetValue(prefix, out var n) ? n : takenSet.Select(c => SeriesNumber(c, prefix)).DefaultIfEmpty(0).Max() + 1;
            string code;
            while (!takenSet.Add(code = $"{prefix}-{number:00}")) number++;
            codes.Add(code);
            next[prefix] = number + 1;
        }

        return codes;
    }

    private static bool Fits(LeadObjectiveDraft draft, LeadSearchProfile profile, string? market, string? language)
        => profile.Markets.Any(m => m.Code == draft.Market && m.Languages.Contains(draft.Language))
           && (market is null || (draft.Market == market && draft.Language == language))
           && draft.Category.Length is > 0 and <= LeadSearchRules.MaxCategoryLength
           && draft.Brief.Length is > 0 and <= LeadSearchRules.MaxBriefLength
           && (draft.City?.Length ?? 0) <= LeadSearchRules.MaxCityLength
           && draft.Queries.Count is > 0 and <= LeadObjectiveRules.MaxQueries
           && draft.Queries.All(q => q.Length <= LeadObjectiveRules.MaxQueryLength);

    private static string QueryKey(string query) => Spaces().Replace(query.Trim(), " ").ToLowerInvariant();

    private static int SeriesNumber(string code, string prefix)
        => code.StartsWith(prefix + "-", StringComparison.Ordinal)
           && int.TryParse(code.AsSpan(prefix.Length + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : 0;

    private static IReadOnlyList<string> Strings(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString() ?? "").ToList()
            : [];

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
