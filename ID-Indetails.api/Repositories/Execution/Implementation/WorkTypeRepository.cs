using ID_Indetails.api.Data;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Execution.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.Execution.Implementation;

public sealed class WorkTypeRepository(IdIndetailsDbContext db) : IWorkTypeRepository
{
    public async Task<IReadOnlyList<WorkType>> ListAsync(bool includeArchived, CancellationToken cancellationToken = default)
        => await db.WorkTypes
            .Where(t => includeArchived || t.ArchivedAt == null)
            .OrderBy(t => t.Position)
            .ThenBy(t => t.Id)
            .ToListAsync(cancellationToken);

    public Task<WorkType?> GetForUpdateAsync(long id, CancellationToken cancellationToken = default)
        => db.WorkTypes.SingleOrDefaultAsync(t => t.Id == id, cancellationToken);

    public Task<bool> NameTakenAsync(string name, long? exceptId, CancellationToken cancellationToken = default)
        => db.WorkTypes.AnyAsync(t => t.Name.ToLower() == name.ToLower() && t.Id != exceptId, cancellationToken);

    public async Task<IReadOnlySet<long>> UsedIdsAsync(CancellationToken cancellationToken = default)
        => (await db.ProjectWorkItems.Select(i => i.WorkTypeId).Distinct().ToListAsync(cancellationToken)).ToHashSet();

    public Task<bool> InUseAsync(long id, CancellationToken cancellationToken = default)
        => db.ProjectWorkItems.AnyAsync(i => i.WorkTypeId == id, cancellationToken);

    public void Add(WorkType type) => db.WorkTypes.Add(type);

    public void Remove(WorkType type) => db.WorkTypes.Remove(type);
}
