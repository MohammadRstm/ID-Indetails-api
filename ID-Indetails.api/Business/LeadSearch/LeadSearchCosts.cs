namespace ID_Indetails.api.Business.LeadSearch;

/// <summary>What one search is expected to cost, step by step, from the configured estimates.</summary>
public sealed record LeadSearchEstimate(
    int Objectives,
    int ExaSearches,
    int ApproachA,
    int PagesToCheck,
    decimal ExaUsd,
    decimal TriageUsd,
    decimal ApproachAUsd,
    decimal CheckUsd)
{
    public decimal TotalUsd => ExaUsd + TriageUsd + ApproachAUsd + CheckUsd;
}

/// <summary>The per-call figures the estimate is built from (<c>LeadSearch:Estimates</c>, <c>Research:Prices</c>).</summary>
public sealed record LeadSearchPrices(decimal ExaSearchUsd, decimal TriageBatchUsd, decimal ApproachAObjectiveUsd, decimal CheckUsd);

/// <summary>
/// The estimate shown before a search and the rule that lets it start (docs/lead-search.md, "Costs"). Every active
/// objective's queries go to Exa; at most <c>results ÷ batch size</c> triage calls follow; approach A runs on the active
/// high-value objectives; then up to the settings' pages are checked. A search starts only if its estimate fits under its
/// own cap and under what is left of the month's.
/// </summary>
public static class LeadSearchCosts
{
    public static LeadSearchEstimate Estimate(
        int objectives, int exaSearches, int approachA, int pagesToCheck, int resultsPerSearch, int triageBatchSize, LeadSearchPrices prices)
    {
        var results = exaSearches * resultsPerSearch;
        var batches = (results + triageBatchSize - 1) / triageBatchSize;
        var pages = Math.Min(pagesToCheck, results + approachA * resultsPerSearch);
        return new LeadSearchEstimate(
            objectives,
            exaSearches,
            approachA,
            pages,
            exaSearches * prices.ExaSearchUsd,
            batches * prices.TriageBatchUsd,
            approachA * prices.ApproachAObjectiveUsd,
            pages * prices.CheckUsd);
    }

    public static decimal MonthLeft(decimal monthCapUsd, decimal spentThisMonthUsd) => Math.Max(0, monthCapUsd - spentThisMonthUsd);

    /// <summary>The most a search may spend: its own cap, or what is left of the month's when that is less.</summary>
    public static decimal CapFor(decimal searchCapUsd, decimal monthCapUsd, decimal spentThisMonthUsd)
        => Math.Min(searchCapUsd, MonthLeft(monthCapUsd, spentThisMonthUsd));

    public static bool Fits(decimal estimateUsd, decimal searchCapUsd, decimal monthCapUsd, decimal spentThisMonthUsd)
        => estimateUsd <= CapFor(searchCapUsd, monthCapUsd, spentThisMonthUsd);
}
