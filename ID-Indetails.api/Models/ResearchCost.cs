using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Models;

/// <summary>
/// One paid call a research service made, and what it cost: the ledger behind the services' caps (docs/research.md,
/// "Costs"). Written the moment the call returns, never edited.
/// </summary>
public class ResearchCost
{
    public long Id { get; set; }

    public ResearchService Service { get; set; }

    public ResearchProvider Provider { get; set; }

    /// <summary>The step the call served, such as <c>exa_search</c>, <c>triage</c> or <c>check</c>.</summary>
    public string Purpose { get; set; } = string.Empty;

    public string? Model { get; set; }

    public int InputTokens { get; set; }

    public int OutputTokens { get; set; }

    public int CacheReadTokens { get; set; }

    public int CacheWriteTokens { get; set; }

    public int WebSearches { get; set; }

    public int WebFetches { get; set; }

    /// <summary>Calls billed per request rather than per token (Exa's searches).</summary>
    public int Units { get; set; }

    public decimal CostUsd { get; set; }

    /// <summary>The provider reported no cost, so it was worked out from the configured prices.</summary>
    public bool Estimated { get; set; }

    /// <summary>The service's own search the call belongs to (each service keeps its own searches table).</summary>
    public long? SearchId { get; set; }

    public DateTime OccurredAt { get; set; }
}
