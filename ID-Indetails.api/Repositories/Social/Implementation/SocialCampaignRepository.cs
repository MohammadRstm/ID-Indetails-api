using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Social.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.Social.Implementation;

public sealed class SocialCampaignRepository(IdIndetailsDbContext db) : ISocialCampaignRepository
{
    public void Add(SocialCampaign campaign) => db.SocialCampaigns.Add(campaign);

    public Task<SocialCampaign?> GetAsync(long id, bool forUpdate = false, CancellationToken cancellationToken = default)
        => (forUpdate ? db.SocialCampaigns : db.SocialCampaigns.AsNoTracking())
            .SingleOrDefaultAsync(c => c.Id == id && c.DeletedAt == null, cancellationToken);

    public async Task<IReadOnlyList<SocialCampaign>> ListAsync(int take, CancellationToken cancellationToken = default)
        => await db.SocialCampaigns.AsNoTracking()
            .Where(c => c.DeletedAt == null)
            .OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<long, string>> NamesAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default)
        => await db.SocialCampaigns.AsNoTracking()
            .Where(c => ids.Contains(c.Id) && c.DeletedAt == null)
            .ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);

    public async Task<IReadOnlyDictionary<long, SocialCampaignRules.PostCounts>> PostCountsAsync(
        IReadOnlyCollection<long> campaignIds, CancellationToken cancellationToken = default)
    {
        var counts = await db.SocialPosts.AsNoTracking()
            .Where(p => p.DeletedAt == null && p.CampaignId != null && campaignIds.Contains(p.CampaignId.Value))
            .GroupBy(p => new { CampaignId = p.CampaignId!.Value, p.Status })
            .Select(g => new { g.Key.CampaignId, g.Key.Status, Count = g.Count() })
            .ToListAsync(cancellationToken);
        return counts.GroupBy(c => c.CampaignId).ToDictionary(
            g => g.Key,
            g => new SocialCampaignRules.PostCounts(
                g.Sum(c => c.Count),
                g.Where(c => c.Status is SocialPostStatus.Draft or SocialPostStatus.Failed).Sum(c => c.Count),
                g.Where(c => c.Status is SocialPostStatus.AwaitingApproval or SocialPostStatus.Scheduled or SocialPostStatus.Publishing).Sum(c => c.Count),
                g.Where(c => c.Status is SocialPostStatus.Published or SocialPostStatus.PartlyPublished).Sum(c => c.Count)));
    }

    public async Task<IReadOnlyList<SocialPost>> PostsAsync(long campaignId, int take, CancellationToken cancellationToken = default)
        => await db.SocialPosts.AsNoTracking()
            .Where(p => p.DeletedAt == null && p.CampaignId == campaignId)
            .Include(p => p.Media.OrderBy(m => m.Position)).ThenInclude(m => m.Asset)
            .Include(p => p.Targets.OrderBy(t => t.Id)).ThenInclude(t => t.Account)
            .AsSplitQuery()
            // in the order they go out, the ones with no time yet last
            .OrderBy(p => p.ScheduledAt == null).ThenBy(p => p.ScheduledAt).ThenBy(p => p.Id)
            .Take(take)
            .ToListAsync(cancellationToken);

    public Task ReleasePostsAsync(long campaignId, CancellationToken cancellationToken = default)
        => db.SocialPosts.Where(p => p.CampaignId == campaignId)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.CampaignId, (long?)null), cancellationToken);

    public async Task<IReadOnlySet<long>> PlannedWebsiteProjectIdsAsync(CancellationToken cancellationToken = default)
        => (await db.SocialCampaigns.AsNoTracking()
            .Where(c => c.DeletedAt == null && c.WebsiteProjectId != null)
            .Select(c => c.WebsiteProjectId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken)).ToHashSet();

    public async Task<bool> SetPostCampaignAsync(long postId, long? campaignId, CancellationToken cancellationToken = default)
        => await db.SocialPosts.Where(p => p.Id == postId && p.DeletedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.CampaignId, campaignId), cancellationToken) == 1;
}
