using System.Text.Json;

namespace ID_Indetails.api.Business.LeadSearch;

/// <summary>What an objective and the profile may hold (docs/lead-search.md, "Setup").</summary>
public static class LeadObjectiveRules
{
    public static readonly IReadOnlyList<string> Languages = ["ar", "fr", "en"];

    public const int MaxQueries = 5;
    public const int MaxQueryLength = 300;
    public const int MaxMarkets = 20;
    public const int MaxMarketNameLength = 80;
    public const int MaxListItems = 30;

    /// <summary>An objective's queries: trimmed, without blanks or repeats.</summary>
    public static IReadOnlyList<string> Queries(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        return (JsonSerializer.Deserialize<List<string>>(json) ?? []).Select(q => q.Trim()).Where(q => q.Length > 0).Distinct().ToList();
    }
}
