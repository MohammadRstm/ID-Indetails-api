using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Social.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.Social.Implementation;

public sealed class SocialAdsRepository(IdIndetailsDbContext db) : ISocialAdsRepository
{
    public async Task<IReadOnlyList<SocialAdCampaign>> ListCampaignsAsync(bool forUpdate = false, CancellationToken cancellationToken = default)
        => await (forUpdate ? db.SocialAdCampaigns : db.SocialAdCampaigns.AsNoTracking())
            .Include(c => c.Target).ThenInclude(t => t!.Account)
            .OrderByDescending(c => c.StartsAt ?? c.CreatedAt).ThenByDescending(c => c.Id)
            .ToListAsync(cancellationToken);

    public Task<SocialAdCampaign?> GetCampaignAsync(long id, bool forUpdate = false, CancellationToken cancellationToken = default)
        => (forUpdate ? db.SocialAdCampaigns : db.SocialAdCampaigns.AsNoTracking())
            .Include(c => c.Target).ThenInclude(t => t!.Account)
            .SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    public void Add(SocialAdCampaign campaign) => db.SocialAdCampaigns.Add(campaign);

    public void Add(SocialAdMetric metric) => db.SocialAdMetrics.Add(metric);

    public void Add(SocialLead lead) => db.SocialLeads.Add(lead);

    public Task<SocialAdMetric?> GetMetricAsync(long campaignId, DateOnly day, CancellationToken cancellationToken = default)
        => db.SocialAdMetrics.SingleOrDefaultAsync(m => m.CampaignId == campaignId && m.Day == day, cancellationToken);

    public async Task<IReadOnlyList<SocialAdMetric>> MetricsAsync(DateOnly from, DateOnly to, long? campaignId = null, CancellationToken cancellationToken = default)
        => await db.SocialAdMetrics.AsNoTracking()
            .Where(m => m.Day >= from && m.Day <= to && (campaignId == null || m.CampaignId == campaignId))
            .OrderBy(m => m.Day)
            .ToListAsync(cancellationToken);

    public async Task ReplaceBreakdownsAsync(
        long campaignId, SocialAdDimension dimension, DateOnly from, IReadOnlyList<SocialAdBreakdown> rows, CancellationToken cancellationToken = default)
    {
        // a part read again keeps its row: removing and adding the same day and key in one save trips the unique index
        // the platform decides which days it answers with, so the days it gave are replaced even when earlier than asked
        var first = rows.Count > 0 && rows.Min(r => r.Day) < from ? rows.Min(r => r.Day) : from;
        var kept = await db.SocialAdBreakdowns
            .Where(b => b.CampaignId == campaignId && b.Dimension == dimension && b.Day >= first)
            .ToListAsync(cancellationToken);
        var byPart = kept.ToDictionary(b => (b.Day, Key: b.Key.ToLowerInvariant()));
        foreach (var row in rows)
        {
            if (byPart.Remove((row.Day, row.Key.ToLowerInvariant()), out var existing))
            {
                (existing.Spend, existing.Reach, existing.Impressions, existing.Clicks, existing.Results)
                    = (row.Spend, row.Reach, row.Impressions, row.Clicks, row.Results);
            }
            else
            {
                db.SocialAdBreakdowns.Add(row);
            }
        }

        db.SocialAdBreakdowns.RemoveRange(byPart.Values);
    }

    public async Task<IReadOnlyList<SocialAdBreakdown>> BreakdownsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
        => await db.SocialAdBreakdowns.AsNoTracking().Where(b => b.Day >= from && b.Day <= to).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SocialAdSpend>> SpendAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken = default)
        => await (from metric in db.SocialAdMetrics.AsNoTracking()
                  join campaign in db.SocialAdCampaigns.AsNoTracking() on metric.CampaignId equals campaign.Id
                  where metric.Day >= first && metric.Day <= last && metric.Spend != 0
                  group metric by new { metric.Day, campaign.Currency } into day
                  select new SocialAdSpend(day.Key.Day, day.Key.Currency, day.Sum(m => m.Spend)))
            .ToListAsync(cancellationToken);

    public async Task<DateTime?> LastReadAtAsync(CancellationToken cancellationToken = default)
        => await db.SocialAdCampaigns.AsNoTracking().MaxAsync(c => c.ReadAt, cancellationToken);

    public async Task<(IReadOnlyList<SocialLead> Leads, int Total)> ListLeadsAsync(SocialLeadFilter filter, CancellationToken cancellationToken = default)
    {
        var query = db.SocialLeads.AsNoTracking().Include(l => l.Campaign).AsQueryable();
        if (filter.Status is { } status)
        {
            query = query.Where(l => l.Status == status);
        }

        if (filter.CampaignId is { } campaignId)
        {
            query = query.Where(l => l.CampaignId == campaignId);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim();
            query = query.Where(l => l.FullName!.Contains(search) || l.Phone!.Contains(search) || l.Email!.Contains(search) || l.FormName!.Contains(search));
        }

        var total = await query.CountAsync(cancellationToken);
        var leads = await query.OrderByDescending(l => l.SentAt).ThenByDescending(l => l.Id).Skip(filter.Skip).Take(filter.Take).ToListAsync(cancellationToken);
        return (leads, total);
    }

    public Task<SocialLead?> GetLeadAsync(long id, bool forUpdate = false, CancellationToken cancellationToken = default)
        => (forUpdate ? db.SocialLeads : db.SocialLeads.AsNoTracking()).Include(l => l.Campaign).SingleOrDefaultAsync(l => l.Id == id, cancellationToken);

    public async Task<IReadOnlySet<string>> KnownLeadsAsync(IReadOnlyCollection<string> externalIds, CancellationToken cancellationToken = default)
        => externalIds.Count == 0
            ? new HashSet<string>()
            : (await db.SocialLeads.AsNoTracking().Where(l => externalIds.Contains(l.ExternalId)).Select(l => l.ExternalId).ToListAsync(cancellationToken)).ToHashSet();

    public async Task<DateTime?> LatestLeadAsync(string formId, CancellationToken cancellationToken = default)
        => await db.SocialLeads.AsNoTracking().Where(l => l.FormId == formId).MaxAsync(l => (DateTime?)l.SentAt, cancellationToken);

    public Task<int> NewLeadsAsync(CancellationToken cancellationToken = default)
        => db.SocialLeads.CountAsync(l => l.Status == SocialLeadStatus.New, cancellationToken);

    public Task<SocialPostTarget?> GetTargetAsync(long targetId, CancellationToken cancellationToken = default)
        => db.SocialPostTargets.AsNoTracking()
            .Include(t => t.Account)
            .Include(t => t.Post)
            .SingleOrDefaultAsync(t => t.Id == targetId && t.Post.DeletedAt == null, cancellationToken);

    public Task<bool> ClientExistsAsync(long clientId, CancellationToken cancellationToken = default)
        => db.Clients.AnyAsync(c => c.Id == clientId, cancellationToken);

    public async Task<string?> PersonNameAsync(long userId, CancellationToken cancellationToken = default)
        => await db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => ((u.FirstName ?? string.Empty) + " " + (u.LastName ?? string.Empty)).Trim())
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Project>> MarkProjectsAsync(DateOnly since, DateTime sinceUtc, CancellationToken cancellationToken = default)
        => await db.Projects.AsNoTracking()
            .Include(p => p.Client)
            .Include(p => p.ProjectType)
            .Where(p => p.BillingType == BillingType.Client && p.ClientId != null
                && (p.StartDate >= since || (p.CompletedAt != null && p.CompletedAt >= sinceUtc)))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<long, long>> CampaignProjectsAsync(IReadOnlyCollection<long> campaignIds, CancellationToken cancellationToken = default)
    {
        var rows = await db.SocialCampaigns.AsNoTracking()
            .Where(c => campaignIds.Contains(c.Id))
            .Select(c => new
            {
                c.Id,
                Project = c.ProjectId ?? db.WebsiteProjects.Where(w => w.Id == c.WebsiteProjectId).Select(w => w.ProjectId).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        return rows.Where(r => r.Project is not null).ToDictionary(r => r.Id, r => r.Project!.Value);
    }

    public async Task<IReadOnlyList<Project>> ProjectsAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default)
        => await db.Projects.AsNoTracking().Include(p => p.ProjectType).Where(p => ids.Contains(p.Id)).ToListAsync(cancellationToken);
}
