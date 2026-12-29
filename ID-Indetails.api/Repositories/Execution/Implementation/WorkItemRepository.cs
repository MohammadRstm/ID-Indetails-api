using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Business.Execution;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Execution.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.Execution.Implementation;

public sealed class WorkItemRepository(IdIndetailsDbContext db) : IWorkItemRepository
{
    public Task<IReadOnlyList<ProjectWorkItem>> LiveAsync(long projectId, CancellationToken cancellationToken = default)
        => LiveAsync([projectId], cancellationToken);

    public async Task<IReadOnlyList<ProjectWorkItem>> LiveAsync(IReadOnlyCollection<long> projectIds, CancellationToken cancellationToken = default)
        => await db.ProjectWorkItems.AsNoTracking()
            .Include(i => i.WorkType)
            .Where(i => projectIds.Contains(i.ProjectId) && i.RemovedAt == null)
            .OrderBy(i => i.WorkType.Position)
            .ThenBy(i => i.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<long, int>> LateCountsAsync(
        IReadOnlyCollection<long> projectIds, DateOnly today, CancellationToken cancellationToken = default)
        => await db.ProjectWorkItems
            .Where(i => projectIds.Contains(i.ProjectId) && i.RemovedAt == null && i.Deadline < today && i.ProgressPct < 100)
            .GroupBy(i => i.ProjectId)
            .Select(g => new { ProjectId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.ProjectId, g => g.Count, cancellationToken);

    public async Task<IReadOnlyList<ProjectWorkItem>> AllForUpdateAsync(long projectId, CancellationToken cancellationToken = default)
        => await db.ProjectWorkItems
            .Include(i => i.WorkType)
            .Where(i => i.ProjectId == projectId)
            .OrderBy(i => i.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ProjectWorkItem>> ForUpdateAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default)
        => await db.ProjectWorkItems.Include(i => i.WorkType).Where(i => ids.Contains(i.Id)).OrderBy(i => i.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<WorkItemReportRow>> ReportsAsync(long projectId, CancellationToken cancellationToken = default)
        => await ReportsOfAsync(
            await db.ProjectWorkItems.Where(i => i.ProjectId == projectId && i.RemovedAt == null).Select(i => i.Id).ToListAsync(cancellationToken),
            cancellationToken);

    public async Task<IReadOnlyList<WorkItemReportRow>> ReportsOfAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var changes = await db.ProjectWorkItemChanges.AsNoTracking()
            .Where(c => ids.Contains(c.WorkItemId))
            .OrderBy(c => c.Id)
            .Select(c => new
            {
                c.WorkItemId, c.ChangedAt, c.ProgressPct, c.Reason, c.ChangedById, c.ChangedBy.FirstName, c.ChangedBy.LastName, c.ChangedBy.Email,
            })
            .ToListAsync(cancellationToken);
        var work = await db.WorkEntries.AsNoTracking()
            .Where(e => e.WorkItemId != null && ids.Contains(e.WorkItemId.Value) && e.DeletedAt == null)
            .OrderBy(e => e.Id)
            .Select(e => new
            {
                WorkItemId = e.WorkItemId!.Value, ProgressPct = e.ProgressPct!.Value, e.EndedAt, LoggedAt = e.UpdatedAt ?? e.CreatedAt,
                e.UserId, e.User.FirstName, e.User.LastName, e.User.Email,
            })
            .ToListAsync(cancellationToken);

        // sorting keeps the order of equal times: work said at the very time of a correction comes after it
        return changes
            .Select(r => new WorkItemReportRow(
                r.WorkItemId, r.Reason is null ? WorkItemReportKind.Start : WorkItemReportKind.Correction, r.ChangedAt, r.ProgressPct,
                r.ChangedById, PersonName.Of(r.FirstName, r.LastName, r.Email), r.Reason))
            .Concat(work.Select(w => new WorkItemReportRow(
                w.WorkItemId, WorkItemReportKind.Work, WorkItemRules.SaidAt(w.EndedAt, w.LoggedAt), w.ProgressPct,
                w.UserId, PersonName.Of(w.FirstName, w.LastName, w.Email), null)))
            .OrderBy(r => r.At)
            .ToList();
    }

    public async Task<IReadOnlyList<long>> SitesOfAsync(
        IReadOnlyCollection<long> projectIds, IReadOnlyCollection<long> entryIds, CancellationToken cancellationToken = default)
    {
        var ids = await db.WorkEntries.Where(e => entryIds.Contains(e.Id)).Select(e => e.ProjectId).ToListAsync(cancellationToken);
        ids.AddRange(projectIds);
        return await db.Projects
            .Where(p => ids.Contains(p.Id) && p.DomainCode == DomainCodes.Execution)
            .OrderBy(p => p.Id)
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);
    }

    public void Add(ProjectWorkItem item) => db.ProjectWorkItems.Add(item);

    public void AddChange(ProjectWorkItemChange change) => db.ProjectWorkItemChanges.Add(change);
}
