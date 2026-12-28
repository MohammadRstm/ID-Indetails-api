using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.Execution.Abstraction;

/// <summary>A percentage said for one of a site's items, by whom.</summary>
public sealed record WorkItemReportRow(long WorkItemId, WorkItemReportKind Kind, DateTime At, byte ProgressPct, long ById, string ByName, string? Reason);

/// <summary>An Execution site's work items and what was said of them.</summary>
public interface IWorkItemRepository
{
    /// <summary>The site's items, with their types, in the types' order. Untracked.</summary>
    Task<IReadOnlyList<ProjectWorkItem>> LiveAsync(long projectId, CancellationToken cancellationToken = default);

    /// <summary>Every item the site has or had, with their types, tracked. Call with the project's row locked.</summary>
    Task<IReadOnlyList<ProjectWorkItem>> AllForUpdateAsync(long projectId, CancellationToken cancellationToken = default);

    /// <summary>What was said of the site's live items, oldest first.</summary>
    Task<IReadOnlyList<WorkItemReportRow>> ReportsAsync(long projectId, CancellationToken cancellationToken = default);

    void Add(ProjectWorkItem item);

    void AddChange(ProjectWorkItemChange change);
}
