using ID_Indetails.api.Models;

namespace ID_Indetails.api.Services.Projects.Abstraction;

/// <summary>
/// Keeps the cached <c>projects.progress_pct</c> in step: a Design project's with its requirements, an Execution site's
/// with its work items (requirements never move a site's).
/// </summary>
public interface IProjectProgress
{
    /// <summary>
    /// Recalculates the progress of a tracked project from what was saved of it and stages a <c>progress_set</c> event
    /// when it changed. Call inside the transaction that changed it. A site with no work items yet keeps the progress it
    /// has.
    /// </summary>
    Task RefreshAsync(Project project, long actorId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The same for a project being reopened: a site with no work items goes back to the progress it had when it was
    /// finalised, at <paramref name="closedAt"/>.
    /// </summary>
    Task RefreshReopenedAsync(Project project, long actorId, DateTime? closedAt, CancellationToken cancellationToken = default);

    /// <summary>
    /// Design only. Sets the progress by hand (0–100), which requirements then leave alone, or, with null, puts it back to following
    /// them. Stages a <c>progress_set</c> event when the percentage changes. Call inside a transaction.
    /// </summary>
    Task SetAsync(Project project, byte? percent, long actorId, CancellationToken cancellationToken = default);
}
