using ID_Indetails.api.Data;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Social.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.Social.Implementation;

public sealed class SocialOutcomesRepository(IdIndetailsDbContext db) : ISocialOutcomesRepository
{
    public async Task ReplaceVisitsAsync(DateOnly from, DateOnly to, IReadOnlyList<SocialLinkVisit> rows, CancellationToken cancellationToken = default)
    {
        var stored = await db.SocialLinkVisits.Where(v => v.Day >= from && v.Day <= to).ToListAsync(cancellationToken);
        var byKey = stored.ToDictionary(v => (v.Day, v.Source, v.Medium, v.Campaign));
        foreach (var row in rows)
        {
            // updated in place: a delete and an insert of the same key in one save would trip the unique index
            if (byKey.Remove((row.Day, row.Source, row.Medium, row.Campaign), out var kept))
            {
                kept.Sessions = row.Sessions;
                kept.Visitors = row.Visitors;
                kept.ContactSends = row.ContactSends;
                kept.ReadAt = row.ReadAt;
            }
            else
            {
                db.SocialLinkVisits.Add(row);
            }
        }

        db.SocialLinkVisits.RemoveRange(byKey.Values);
    }

    public async Task<IReadOnlyList<SocialLinkVisit>> VisitsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
        => await db.SocialLinkVisits.AsNoTracking().Where(v => v.Day >= from && v.Day <= to).ToListAsync(cancellationToken);

    public async Task<DateTime?> VisitsReadAtAsync(CancellationToken cancellationToken = default)
        => await db.SocialLinkVisits.MaxAsync(v => (DateTime?)v.ReadAt, cancellationToken);
}
