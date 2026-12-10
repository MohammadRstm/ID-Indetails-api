using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Services.Research.Abstraction;

/// <summary>Which spend a cap limits: the service's calendar month (UTC), or one search.</summary>
public enum ResearchCapScope
{
    Month,
    Search,
}

public sealed record ResearchCap(ResearchCapScope Scope, decimal LimitUsd);

/// <summary>Whose money a call spends and the caps it must stay within.</summary>
public sealed record ResearchBudget(ResearchService Service, long? SearchId, IReadOnlyList<ResearchCap> Caps);

/// <summary>What one paid call used, as the ledger records it.</summary>
public sealed record ResearchCostEntry(
    ResearchProvider Provider,
    string Purpose,
    string? Model,
    decimal CostUsd,
    bool Estimated,
    int InputTokens = 0,
    int OutputTokens = 0,
    int CacheReadTokens = 0,
    int CacheWriteTokens = 0,
    int WebSearches = 0,
    int WebFetches = 0,
    int Units = 0);

/// <summary>
/// The research services' spending (docs/research.md, "Costs"). Before each paid call the caller holds room for its
/// estimate; the hold is refused with <see cref="ResearchCapReachedException"/> when what is spent, what other calls hold
/// and the estimate together pass any of the budget's caps. Once the call returns, its real cost is written to the ledger
/// at once, in a scope of its own so nothing the caller does later can lose it, and the hold is let go.
/// </summary>
public interface IResearchSpending
{
    Task<ResearchHold> HoldAsync(ResearchBudget budget, decimal estimateUsd, CancellationToken cancellationToken = default);

    Task RecordAsync(ResearchHold hold, ResearchCostEntry cost, CancellationToken cancellationToken = default);

    /// <summary>What the service spent this calendar month (UTC).</summary>
    Task<decimal> SpentThisMonthAsync(ResearchService service, CancellationToken cancellationToken = default);

    /// <summary>What one search of the service spent.</summary>
    Task<decimal> SpentOnSearchAsync(ResearchService service, long searchId, CancellationToken cancellationToken = default);
}

/// <summary>Room held under a budget's caps for one call. Disposing it lets the room go; only the first dispose counts.</summary>
public sealed class ResearchHold(ResearchBudget budget, decimal amount, Action<ResearchHold> release) : IDisposable
{
    private int _released;

    public ResearchBudget Budget => budget;

    public decimal Amount => amount;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _released, 1) == 0)
        {
            release(this);
        }
    }
}

/// <summary>A call would have passed one of its budget's caps, so it wasn't made.</summary>
public sealed class ResearchCapReachedException(ResearchCapScope scope, decimal limitUsd)
    : Exception($"The research {scope.ToString().ToLowerInvariant()} cap of ${limitUsd:0.00} would be passed.")
{
    public ResearchCapScope Scope { get; } = scope;

    public decimal LimitUsd { get; } = limitUsd;
}
