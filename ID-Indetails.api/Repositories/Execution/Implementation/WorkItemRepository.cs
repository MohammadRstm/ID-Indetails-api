using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Execution.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.Execution.Implementation;

public sealed class WorkItemRepository(IdIndetailsDbContext db) : IWorkItemRepository
{
    public async Task<IReadOnlyList<ProjectWorkItem>> LiveAsync(long projectId, CancellationToken cancellationToken = default)
        => await db.ProjectWorkItems.AsNoTracking()
            .Include(i => i.WorkType)
            .Where(i => i.ProjectId == projectId && i.RemovedAt == null)
            .OrderBy(i => i.WorkType.Position)
            .ThenBy(i => i.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ProjectWorkItem>> AllForUpdateAsync(long projectId, CancellationToken cancellationToken = default)
        => await db.ProjectWorkItems
            .Include(i => i.WorkType)
            .Where(i => i.ProjectId == projectId)
            .OrderBy(i => i.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<WorkItemReportRow>> ReportsAsync(long projectId, CancellationToken cancellationToken = default)
    {
        var rows = await db.ProjectWorkItemChanges.AsNoTracking()
            .Where(c => c.WorkItem.ProjectId == projectId && c.WorkItem.RemovedAt == null)
            .OrderBy(c => c.ChangedAt)
            .ThenBy(c => c.Id)
            .Select(c => new
            {
                c.WorkItemId, c.ChangedAt, c.ProgressPct, c.Reason, c.ChangedById, c.ChangedBy.FirstName, c.ChangedBy.LastName, c.ChangedBy.Email,
            })
            .ToListAsync(cancellationToken);
        return rows
            .Select(r => new WorkItemReportRow(
                r.WorkItemId, r.Reason is null ? WorkItemReportKind.Start : WorkItemReportKind.Correction, r.ChangedAt, r.ProgressPct,
                r.ChangedById, PersonName.Of(r.FirstName, r.LastName, r.Email), r.Reason))
            .ToList();
    }

    public void Add(ProjectWorkItem item) => db.ProjectWorkItems.Add(item);

    public void AddChange(ProjectWorkItemChange change) => db.ProjectWorkItemChanges.Add(change);
}
