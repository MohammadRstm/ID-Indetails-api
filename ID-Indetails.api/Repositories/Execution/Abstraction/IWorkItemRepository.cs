using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.Execution.Abstraction;

/// <summary>A percentage said for one of a site's items, by whom. One said with hours never says how many.</summary>
public sealed record WorkItemReportRow(long WorkItemId, WorkItemReportKind Kind, DateTime At, byte ProgressPct, long ById, string ByName, string? Reason);

/// <summary>An Execution site's work items and what was said of them.</summary>
public interface IWorkItemRepository
{
    /// <summary>The site's items, with their types, in the types' order. Untracked.</summary>
    Task<IReadOnlyList<ProjectWorkItem>> LiveAsync(long projectId, CancellationToken cancellationToken = default);

    /// <summary>The same of several sites.</summary>
    Task<IReadOnlyList<ProjectWorkItem>> LiveAsync(IReadOnlyCollection<long> projectIds, CancellationToken cancellationToken = default);

    /// <summary>How many of each site's items are past their deadline and not done, by site; one with none isn't there.</summary>
    Task<IReadOnlyDictionary<long, int>> LateCountsAsync(
        IReadOnlyCollection<long> projectIds, DateOnly today, CancellationToken cancellationToken = default);

    /// <summary>Every item the site has or had, with their types, tracked. Call with the project's row locked.</summary>
    Task<IReadOnlyList<ProjectWorkItem>> AllForUpdateAsync(long projectId, CancellationToken cancellationToken = default);

    /// <summary>The given items, on their sites or taken off, with their types, tracked. Call with their projects' rows locked.</summary>
    Task<IReadOnlyList<ProjectWorkItem>> ForUpdateAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default);

    /// <summary>What was said of the site's live items, with hours or by whoever leads it, in the order it counts.</summary>
    Task<IReadOnlyList<WorkItemReportRow>> ReportsAsync(long projectId, CancellationToken cancellationToken = default);

    /// <summary>The same of the given items, on their sites or taken off.</summary>
    Task<IReadOnlyList<WorkItemReportRow>> ReportsOfAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default);

    /// <summary>The Execution sites among the given projects and the projects of the given entries (deleted ones too), by id.</summary>
    Task<IReadOnlyList<long>> SitesOfAsync(
        IReadOnlyCollection<long> projectIds, IReadOnlyCollection<long> entryIds, CancellationToken cancellationToken = default);

    void Add(ProjectWorkItem item);

    void AddChange(ProjectWorkItemChange change);
}
