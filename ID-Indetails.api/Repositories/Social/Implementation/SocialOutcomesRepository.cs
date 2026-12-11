using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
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

    public void AddEnquiry(WebsiteEnquiry enquiry) => db.WebsiteEnquiries.Add(enquiry);

    public async Task<(IReadOnlyList<WebsiteEnquiry> Enquiries, int Total)> ListEnquiriesAsync(WebsiteEnquiryFilter filter, CancellationToken cancellationToken = default)
    {
        var query = db.WebsiteEnquiries.AsNoTracking().AsQueryable();
        if (filter.Status is { } status)
        {
            query = query.Where(e => e.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim();
            query = query.Where(e => e.Name.Contains(search) || e.Email.Contains(search) || e.Phone!.Contains(search) || e.Message.Contains(search));
        }

        var total = await query.CountAsync(cancellationToken);
        var enquiries = await query.OrderByDescending(e => e.ReceivedAt).ThenByDescending(e => e.Id).Skip(filter.Skip).Take(filter.Take).ToListAsync(cancellationToken);
        return (enquiries, total);
    }

    public async Task<IReadOnlyList<WebsiteEnquiryTrace>> EnquiryTracesAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
        => await db.WebsiteEnquiries.AsNoTracking()
            .Where(e => e.ReceivedAt >= fromUtc && e.ReceivedAt < toUtc)
            .Select(e => new WebsiteEnquiryTrace(e.Source, e.Campaign, e.ClientId))
            .ToListAsync(cancellationToken);

    public Task<int> NewEnquiriesAsync(CancellationToken cancellationToken = default)
        => db.WebsiteEnquiries.CountAsync(e => e.Status == SocialLeadStatus.New, cancellationToken);

    public async Task<WebsiteEnquiry?> GetEnquiryAsync(long id, bool forUpdate = false, CancellationToken cancellationToken = default)
        => await (forUpdate ? db.WebsiteEnquiries : db.WebsiteEnquiries.AsNoTracking()).SingleOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<int> DeleteEnquiriesAsync(DateTime before, CancellationToken cancellationToken = default)
        => db.WebsiteEnquiries.Where(e => e.ReceivedAt < before && e.ClientId == null).ExecuteDeleteAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<long, string>> CampaignNamesAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default)
        => ids.Count == 0
            ? new Dictionary<long, string>()
            : await db.SocialCampaigns.AsNoTracking().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);

    public Task<bool> ClientExistsAsync(long clientId, CancellationToken cancellationToken = default)
        => db.Clients.AnyAsync(c => c.Id == clientId, cancellationToken);

    public async Task<string?> PersonNameAsync(long userId, CancellationToken cancellationToken = default)
        => await db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => ((u.FirstName ?? string.Empty) + " " + (u.LastName ?? string.Empty)).Trim())
            .SingleOrDefaultAsync(cancellationToken);
}
