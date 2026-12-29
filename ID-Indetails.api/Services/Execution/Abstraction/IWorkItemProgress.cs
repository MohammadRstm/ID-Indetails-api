namespace ID_Indetails.api.Services.Execution.Abstraction;

/// <summary>
/// Keeps a site's work items, and the site's progress with them, in step with the hours logged on them: an item is where
/// the latest percentage said for it puts it (<see cref="Business.Execution.WorkItemRules.SaidAt"/>).
/// </summary>
public interface IWorkItemProgress
{
    /// <summary>
    /// The sites a change to the hours of these projects and entries may touch. Read before the transaction starts, so the
    /// first thing it reads comes after <see cref="LockSitesAsync"/>.
    /// </summary>
    Task<IReadOnlyList<long>> SitesOfAsync(
        IReadOnlyCollection<long> projectIds, IReadOnlyCollection<long> entryIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Locks the sites until the transaction ends, so what is said of their items is saved one change at a time. Call
    /// before anything else is read in it: the transaction then sees everything said before.
    /// </summary>
    Task LockSitesAsync(IReadOnlyList<long> siteIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Puts each item (null ones are Design hours') at the latest percentage said for it, and its site with it, and tells
    /// whoever leads the site when that lowers one. Call once the hours are saved, inside their transaction.
    /// </summary>
    Task RefreshAsync(IEnumerable<long?> itemIds, long actorId, CancellationToken cancellationToken = default);
}
