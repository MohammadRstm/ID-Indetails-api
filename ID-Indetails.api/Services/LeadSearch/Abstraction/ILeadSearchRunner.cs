namespace ID_Indetails.api.Services.LeadSearch.Abstraction;

/// <summary>
/// Runs Lead Search's queued runs, one at a time, in the background (<c>LeadSearchJob</c>; docs/lead-search.md, "How a
/// search runs").
/// </summary>
public interface ILeadSearchRunner
{
    /// <summary>
    /// Ends the runs a stopped server left running as interrupted. They are never retried, so nothing is paid twice; what
    /// they spent stays in the ledger.
    /// </summary>
    Task InterruptLeftoversAsync(CancellationToken cancellationToken = default);

    /// <summary>Runs the oldest queued run to its end. False when none was queued.</summary>
    Task<bool> RunNextAsync(CancellationToken cancellationToken = default);
}
