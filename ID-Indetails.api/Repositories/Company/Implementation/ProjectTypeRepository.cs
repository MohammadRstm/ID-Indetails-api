using ID_Indetails.api.Data;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Company.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.Company.Implementation;

public sealed class ProjectTypeRepository(IdIndetailsDbContext db) : IProjectTypeRepository
{
    public async Task<IReadOnlyList<ProjectType>> ListAsync(bool includeArchived, CancellationToken cancellationToken = default)
        => await db.ProjectTypes
            .Where(t => includeArchived || t.ArchivedAt == null)
            .OrderBy(t => t.Position)
            .ThenBy(t => t.Id)
            .ToListAsync(cancellationToken);

    public Task<ProjectType?> GetAsync(long id, CancellationToken cancellationToken = default)
        => db.ProjectTypes.AsNoTracking().SingleOrDefaultAsync(t => t.Id == id, cancellationToken);

    public Task<ProjectType?> GetForUpdateAsync(long id, CancellationToken cancellationToken = default)
        => db.ProjectTypes.SingleOrDefaultAsync(t => t.Id == id, cancellationToken);

    public Task<bool> NameTakenAsync(string name, long? exceptId, CancellationToken cancellationToken = default)
        => db.ProjectTypes.AnyAsync(t => t.Name.ToLower() == name.ToLower() && t.Id != exceptId, cancellationToken);

    public async Task<IReadOnlySet<long>> UsedIdsAsync(CancellationToken cancellationToken = default)
        => (await db.Projects.Where(p => p.ProjectTypeId != null).Select(p => p.ProjectTypeId!.Value).Distinct().ToListAsync(cancellationToken))
            .ToHashSet();

    public Task<bool> InUseAsync(long id, CancellationToken cancellationToken = default)
        => db.Projects.AnyAsync(p => p.ProjectTypeId == id, cancellationToken);

    public void Add(ProjectType type) => db.ProjectTypes.Add(type);

    public void Remove(ProjectType type) => db.ProjectTypes.Remove(type);
}
