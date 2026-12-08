using System.Text.Json;

namespace ID_Indetails.api.Business.LeadSearch;

/// <summary>
/// Triage's first read of the search results (docs/lead-search.md, "How a search runs"): a fit from 1 to 10 for each
/// result. A result with a fit of at least <see cref="KeepFit"/> is kept, and the check reads the best of them. A result the
/// model gave no fit is kept at <see cref="KeepFit"/>, since triage only drops what it has looked at.
/// </summary>
public static class LeadTriage
{
    public const int MinFit = 1;
    public const int MaxFit = 10;
    public const int KeepFit = 5;

    public static int[] Fits(JsonElement? reply, int count)
    {
        var fits = Enumerable.Repeat(KeepFit, count).ToArray();
        if (reply is not { } answer) return fits;
        foreach (var decision in LeadJson.Array(answer, "decisions"))
        {
            if (LeadJson.Int(decision, "index") is { } index && index >= 0 && index < count && LeadJson.Int(decision, "fit") is { } fit)
            {
                fits[index] = Math.Clamp(fit, MinFit, MaxFit);
            }
        }

        return fits;
    }

    public static bool IsKept(int fit) => fit >= KeepFit;

    /// <summary>The kept results the check reads: the best fits first, then those more objectives found, then by address.</summary>
    public static IReadOnlyList<T> PickForCheck<T>(IEnumerable<T> results, Func<T, int> fit, Func<T, int> hits, Func<T, string> key, int pages)
        => results
            .Where(r => IsKept(fit(r)))
            .OrderByDescending(fit)
            .ThenByDescending(hits)
            .ThenBy(key, StringComparer.Ordinal)
            .Take(pages)
            .ToList();
}
