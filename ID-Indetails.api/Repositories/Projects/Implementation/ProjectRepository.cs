using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Projects.Abstraction;
using ID_Indetails.api.Repositories.WorkEntries.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.Projects.Implementation;

public sealed class ProjectRepository(IdIndetailsDbContext db) : IProjectRepository
{
    public async Task<(IReadOnlyList<Project> Items, int TotalCount)> SearchAsync(
        ProjectSearch search,
        CancellationToken cancellationToken = default)
    {
        var query = Matching(search);
        var total = search.CountTotal ? await query.CountAsync(cancellationToken) : 0;
        var live = db.WorkEntries.Where(e => e.DeletedAt == null);
        var ordered = search.Sort switch
        {
            ProjectSort.Activity => query.OrderByDescending(p => live.Where(e => e.ProjectId == p.Id).Max(e => (DateTime?)e.StartedAt) ?? p.CreatedAt),
            ProjectSort.Hours => query.OrderByDescending(p => live.Where(e => e.ProjectId == p.Id).Sum(e => (int?)e.DurationMinutes) ?? 0),
            ProjectSort.Progress => query.OrderByDescending(p => p.ProgressPct),
            ProjectSort.Name => query.OrderBy(p => p.Title),
            ProjectSort.Client => query.OrderBy(p => p.Client == null).ThenBy(p => p.Client!.Organisation ?? p.Client!.Name),
            _ => query.OrderByDescending(p => p.StartDate),
        };

        var items = await ordered
            .ThenByDescending(p => p.Id)
            .Include(p => p.Client)
            .Include(p => p.Owner)
            .Include(p => p.ProjectType)
            .Skip((search.Page - 1) * search.PageSize)
            .Take(search.PageSize)
            .ToListAsync(cancellationToken);

        return (items, total);
    }

    public Task<int> CountAsync(ProjectSearch search, CancellationToken cancellationToken = default)
        => Matching(search).CountAsync(cancellationToken);

    public async Task<IReadOnlyList<Project>> MatchingAsync(ProjectSearch search, CancellationToken cancellationToken = default)
        => await Matching(search).ToListAsync(cancellationToken);

    private IQueryable<Project> Matching(ProjectSearch search)
    {
        var domains = search.Domains.ToList();
        var query = db.Projects.AsNoTracking().Where(p => domains.Contains(p.DomainCode));

        if (search.Status is { } status)
        {
            query = query.Where(p => p.Status == status);
        }
        else if (search.ExcludeArchived)
        {
            query = query.Where(p => p.Status != ProjectStatus.Archived);
        }

        if (search.Ids is { } ids)
        {
            query = query.Where(p => ids.Contains(p.Id));
        }

        if (search.ClientId is { } clientId)
        {
            query = query.Where(p => p.ClientId == clientId);
        }

        if (search.BillingType is { } billingType)
        {
            query = query.Where(p => p.BillingType == billingType);
        }

        if (search.Domain is { } domain)
        {
            query = query.Where(p => p.DomainCode == domain);
        }

        if (search.OwnerId is { } ownerId)
        {
            query = query.Where(p => p.OwnerId == ownerId);
        }

        if (search.OpenDuring is { } period)
        {
            query = query.Where(p => p.StartDate <= period.To && (p.CompletedAt == null || p.CompletedAt >= period.FromUtc));
        }

        // a word matches the name, the description or either code, and the full code (ID26Q4001-VK) as one word
        foreach (var word in (search.Text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            query = query.Where(p => p.Title.Contains(word)
                || (p.Description != null && p.Description.Contains(word))
                || (p.ProjectCode + "-" + p.BuildingCode).Contains(word));
        }

        return query;
    }

    public async Task<IReadOnlyList<long>> QuietCompletedAsync(string domain, DateTime beforeUtc, CancellationToken cancellationToken = default)
        => await db.Projects
            .AsNoTracking()
            .Where(p => p.DomainCode == domain
                && p.Status == ProjectStatus.Completed
                && p.CompletedAt != null
                && p.CompletedAt <= beforeUtc
                && !db.ActivityEvents.Any(e => e.ProjectId == p.Id && e.OccurredAt > beforeUtc)
                && !db.PortalMessages.Any(m => m.ProjectId == p.Id && m.CreatedAt > beforeUtc)
                && !db.PortalComments.Any(c => c.ProjectId == p.Id && c.DeletedAt == null && c.CreatedAt > beforeUtc))
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<WorkRow>> RecentWorkAsync(
        IReadOnlyCollection<long> projectIds,
        DateTime fromUtc,
        CancellationToken cancellationToken = default)
        => await db.WorkEntries
            .AsNoTracking()
            .Where(e => projectIds.Contains(e.ProjectId) && e.DeletedAt == null && e.StartedAt >= fromUtc)
            .Select(e => new WorkRow(e.Id, e.UserId, e.ProjectId, e.StartedAt, e.EndedAt, e.DurationMinutes, e.CreatedAt, e.Project.DomainCode))
            .ToListAsync(cancellationToken);

    public Task<Project?> GetAsync(long id, CancellationToken cancellationToken = default)
        => db.Projects
            .AsNoTracking()
            .Include(p => p.Client)
            .Include(p => p.Owner)
            .Include(p => p.ProjectType)
            .Include(p => p.ProgressSetBy)
            .SingleOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<Project?> GetForUpdateAsync(long id, CancellationToken cancellationToken = default)
        => (await db.Projects
            .FromSql($"SELECT * FROM `projects` WHERE `id` = {id} FOR UPDATE")
            .ToListAsync(cancellationToken))
            .SingleOrDefault();

    public async Task<IReadOnlyList<string>> ProjectCodesAsync(string domain, string prefix, CancellationToken cancellationToken = default)
        => await db.Projects.AsNoTracking()
            .Where(p => p.DomainCode == domain && p.ProjectCode.StartsWith(prefix))
            .Select(p => p.ProjectCode)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<string>> OpenProjectTintsAsync(string domain, CancellationToken cancellationToken = default)
        => await db.Projects.AsNoTracking()
            .Where(p => p.DomainCode == domain && (p.Status == ProjectStatus.Active || p.Status == ProjectStatus.Hold) && p.Tint != null)
            .Select(p => p.Tint!)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<(long Id, string Title, string Tint)>> OpenProjectColorsAsync(string domain, CancellationToken cancellationToken = default)
        => (await db.Projects.AsNoTracking()
            .Where(p => p.DomainCode == domain && (p.Status == ProjectStatus.Active || p.Status == ProjectStatus.Hold) && p.Tint != null)
            .OrderBy(p => p.Id)
            .Select(p => new { p.Id, p.Title, Tint = p.Tint! })
            .ToListAsync(cancellationToken))
            .Select(p => (p.Id, p.Title, p.Tint))
            .ToList();

    public async Task<(long Id, string Title)?> CodeHolderAsync(
        string domain,
        string projectCode,
        long? exceptId,
        CancellationToken cancellationToken = default)
    {
        var holder = await db.Projects.AsNoTracking()
            .Where(p => p.DomainCode == domain && p.ProjectCode == projectCode && p.Id != exceptId)
            .Select(p => new { p.Id, p.Title })
            .FirstOrDefaultAsync(cancellationToken);
        return holder is null ? null : (holder.Id, holder.Title);
    }

    public async Task<bool> HasBillingRecordsAsync(long projectId, CancellationToken cancellationToken = default)
        => await db.Invoices.AnyAsync(i => i.ProjectId == projectId, cancellationToken)
            || await db.Payments.AnyAsync(p => p.ProjectId == projectId, cancellationToken);

    public async Task<IReadOnlyList<SiteRecorder>> SiteRecordersAsync(IReadOnlyCollection<long> projectIds, CancellationToken cancellationToken = default)
    {
        var ids = projectIds.ToList();
        var expenses = await db.SiteExpenses.AsNoTracking()
            .Where(m => ids.Contains(m.ProjectId) && m.DeletedAt == null)
            .GroupBy(m => new { m.ProjectId, m.AddedById })
            .Select(g => new { g.Key.ProjectId, UserId = g.Key.AddedById, LastAt = g.Max(m => m.AddedAt) })
            .ToListAsync(cancellationToken);
        var labour = await db.LabourWeeks.AsNoTracking()
            .Where(w => ids.Contains(w.ProjectId))
            .GroupBy(w => new { w.ProjectId, w.SubmittedById })
            .Select(g => new { g.Key.ProjectId, UserId = g.Key.SubmittedById, LastAt = g.Max(w => w.SubmittedAt) })
            .ToListAsync(cancellationToken);

        var recorded = expenses.Concat(labour)
            .GroupBy(r => (r.ProjectId, r.UserId))
            .Select(g => (g.Key.ProjectId, g.Key.UserId, LastAt: g.Max(r => r.LastAt)))
            .ToList();
        var userIds = recorded.Select(r => r.UserId).Distinct().ToList();
        var names = await db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.FirstName, u.LastName, u.Email })
            .ToDictionaryAsync(u => u.Id, u => PersonName.Of(u.FirstName, u.LastName, u.Email), cancellationToken);

        return recorded.Select(r => new SiteRecorder(r.ProjectId, r.UserId, names.GetValueOrDefault(r.UserId, string.Empty), r.LastAt)).ToList();
    }

    public async Task<IReadOnlyList<PaymentChangeRow>> PaymentChangesAsync(long projectId, CancellationToken cancellationToken = default)
    {
        var changes = await db.ProjectPaymentChanges.AsNoTracking()
            .Where(c => c.ProjectId == projectId)
            .OrderByDescending(c => c.ChangedAt).ThenByDescending(c => c.Id)
            .ToListAsync(cancellationToken);
        var userIds = changes.Where(c => c.ChangedById is not null).Select(c => c.ChangedById!.Value).Distinct().ToList();
        var names = await db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.FirstName, u.LastName, u.Email })
            .ToDictionaryAsync(u => u.Id, u => PersonName.Of(u.FirstName, u.LastName, u.Email), cancellationToken);

        return changes.Select(c => new PaymentChangeRow(c, c.ChangedById is { } id ? names.GetValueOrDefault(id) : null)).ToList();
    }

    public void Add(Project project) => db.Projects.Add(project);
}
