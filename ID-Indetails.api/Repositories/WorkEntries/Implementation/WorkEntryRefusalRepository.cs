using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Business.WorkEntries;
using ID_Indetails.api.Data;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.WorkEntries.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.WorkEntries.Implementation;

public sealed class WorkEntryRefusalRepository(IdIndetailsDbContext db, IWorkEntryRepository entries) : IWorkEntryRefusalRepository
{
    public void Add(WorkEntryRefusal refusal) => db.WorkEntryRefusals.Add(refusal);

    public Task<WorkEntry?> EntryOfAsync(long id, CancellationToken cancellationToken = default)
        => db.WorkEntries.AsNoTracking()
            .SingleOrDefaultAsync(e => db.WorkEntryRefusals.Any(r => r.Id == id && r.WorkEntryId == e.Id), cancellationToken);

    public Task<WorkEntryRefusal?> GetForUpdateAsync(long id, CancellationToken cancellationToken = default)
        => db.WorkEntryRefusals.Include(r => r.WorkEntry.Project).SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<WorkEntryRefusal>> BlockedForUpdateAsync(
        long userId, DateTime from, DateTime to, CancellationToken cancellationToken = default)
        => await Standing()
            .Include(r => r.WorkEntry.Project)
            .Where(r => r.WorkEntry.UserId == userId && r.RelogOpenedAt == null && r.WorkEntry.StartedAt >= from && r.WorkEntry.StartedAt < to)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<RefusalView>> ListAsync(long? userId, DateTime from, DateTime to, CancellationToken cancellationToken = default)
    {
        var rows = await Standing()
            .AsNoTracking()
            .Where(r => (userId == null || r.WorkEntry.UserId == userId) && r.WorkEntry.StartedAt >= from && r.WorkEntry.StartedAt < to)
            .OrderBy(r => r.WorkEntry.StartedAt)
            .ThenBy(r => r.Id)
            .Select(r => new
            {
                r.Id, r.WorkEntryId, r.LogStartedAt, r.LogEndedAt, r.Reason, r.RefusedById,
                r.RefusedBy.FirstName, r.RefusedBy.LastName, r.RefusedBy.Email, r.RefusedAt, RelogOpen = r.RelogOpenedAt != null,
            })
            .ToListAsync(cancellationToken);
        var refused = (await entries.ViewsWithRefusedAsync(rows.Select(r => r.WorkEntryId).ToList(), cancellationToken)).ToDictionary(e => e.Id);
        return rows
            .Select(r => new RefusalView(
                r.Id, refused[r.WorkEntryId], r.LogStartedAt, r.LogEndedAt, r.Reason,
                r.RefusedById, PersonName.Of(r.FirstName, r.LastName, r.Email), r.RefusedAt, r.RelogOpen))
            .ToList();
    }

    public async Task<IReadOnlyList<RefusalRules.Stretch>> BlockedAsync(
        long userId, DateTime from, DateTime to, CancellationToken cancellationToken = default)
        => await Overlapping(userId, from, to)
            .Where(r => r.RelogOpenedAt == null)
            .Select(r => new RefusalRules.Stretch(r.WorkEntry.StartedAt, r.WorkEntry.EndedAt))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<OpenedRefusal>> OpenedAsync(
        long userId, DateTime from, DateTime to, CancellationToken cancellationToken = default)
        => await Overlapping(userId, from, to)
            .Where(r => r.RelogOpenedAt != null)
            .Select(r => new OpenedRefusal(r.WorkEntry.StartedAt, r.WorkEntry.EndedAt, r.RefusedById, r.RelogOpenedById ?? r.RefusedById))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<long>> PeopleBlockedAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default)
        => await Standing()
            .Where(r => r.RelogOpenedAt == null && r.WorkEntry.StartedAt >= from && r.WorkEntry.StartedAt < to)
            .Select(r => r.WorkEntry.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

    public Task<bool> IsRefusedAsync(long workEntryId, CancellationToken cancellationToken = default)
        => Standing().AnyAsync(r => r.WorkEntryId == workEntryId, cancellationToken);

    public Task<bool> HasWorkAsync(long userId, DateTime from, DateTime to, DateTime? since, CancellationToken cancellationToken = default)
        => db.WorkEntries.AnyAsync(
            e => e.UserId == userId && e.DeletedAt == null && e.StartedAt < to && e.EndedAt > from
                && (since == null || e.CreatedAt > since || e.UpdatedAt > since),
            cancellationToken);

    private IQueryable<WorkEntryRefusal> Standing() => db.WorkEntryRefusals.Where(r => r.UndoneAt == null);

    private IQueryable<WorkEntryRefusal> Overlapping(long userId, DateTime from, DateTime to)
        => Standing().Where(r => r.WorkEntry.UserId == userId && r.WorkEntry.StartedAt < to && r.WorkEntry.EndedAt > from);
}
