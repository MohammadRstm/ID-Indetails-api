using ID_Indetails.api.Data;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Boa.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.Boa.Implementation;

public sealed class BoaRepository(IdIndetailsDbContext db) : IBoaRepository
{
    public async Task<IReadOnlyList<BoaEntry>> ListAsync(long projectId, CancellationToken cancellationToken = default)
        => await db.BoaEntries.AsNoTracking()
            .Include(b => b.UpdatedBy)
            .Include(b => b.CreatedBy)
            .Where(b => b.ProjectId == projectId)
            .OrderBy(b => b.Date).ThenBy(b => b.Id)
            .ToListAsync(cancellationToken);

    public Task<BoaEntry?> GetAsync(long projectId, long entryId, CancellationToken cancellationToken = default)
        => db.BoaEntries.SingleOrDefaultAsync(b => b.Id == entryId && b.ProjectId == projectId, cancellationToken);

    public void Add(BoaEntry entry) => db.BoaEntries.Add(entry);

    public void Remove(BoaEntry entry) => db.BoaEntries.Remove(entry);
}
