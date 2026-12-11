using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Social.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.Social.Implementation;

public sealed class SocialAnalyticsRepository(IdIndetailsDbContext db) : ISocialAnalyticsRepository
{
    public async Task<IReadOnlyList<SocialTargetToRead>> TargetsToReadAsync(DateTime publishedSince, CancellationToken cancellationToken = default)
        => await (from target in db.SocialPostTargets.AsNoTracking()
                  join account in db.SocialAccounts.AsNoTracking() on target.AccountId equals account.Id
                  where target.Status == SocialTargetStatus.Published && target.ExternalId != null && target.PublishedAt >= publishedSince
                  orderby target.PublishedAt descending
                  select new SocialTargetToRead(target.Id, account.Platform, target.Placement, target.ExternalId!))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SocialTargetWithoutItem>> TargetsWithoutItemAsync(CancellationToken cancellationToken = default)
        => await db.SocialPostTargets.AsNoTracking()
            .Where(t => t.Status == SocialTargetStatus.Published && t.ExternalId != null && t.PublishedAt != null
                && !db.SocialPublishedItems.Any(i => i.TargetId == t.Id))
            .OrderBy(t => t.Id)
            .Select(t => new SocialTargetWithoutItem(
                t.Id, t.AccountId, t.Placement, t.ExternalId!, t.PublishedAt!.Value, t.Permalink,
                t.Post.Media.Count,
                t.Post.Media.OrderBy(m => m.Position).Select(m => m.Asset.Kind == SocialAssetKind.Video).FirstOrDefault()))
            .ToListAsync(cancellationToken);

    public void Add(SocialPublishedItem item) => db.SocialPublishedItems.Add(item);

    public async Task<IReadOnlyList<SocialItemToRead>> ItemsToReadAsync(DateTime publishedSince, CancellationToken cancellationToken = default)
        => await (from item in db.SocialPublishedItems.AsNoTracking()
                  join account in db.SocialAccounts.AsNoTracking() on item.AccountId equals account.Id
                  where item.PublishedAt >= publishedSince && account.Status == SocialAccountStatus.Ok
                  orderby item.PublishedAt descending
                  select new SocialItemToRead(item.Id, account.Platform, item.Format, item.ExternalId, item.PublishedAt))
            .ToListAsync(cancellationToken);

    public Task<SocialPostMetric?> GetPostMetricAsync(long itemId, DateOnly day, CancellationToken cancellationToken = default)
        => db.SocialPostMetrics.SingleOrDefaultAsync(m => m.ItemId == itemId && m.Day == day, cancellationToken);

    public Task<SocialAccountMetric?> GetAccountMetricAsync(long accountId, DateOnly day, CancellationToken cancellationToken = default)
        => db.SocialAccountMetrics.SingleOrDefaultAsync(m => m.AccountId == accountId && m.Day == day, cancellationToken);

    public void Add(SocialPostMetric metric) => db.SocialPostMetrics.Add(metric);

    public void Add(SocialAccountMetric metric) => db.SocialAccountMetrics.Add(metric);

    public async Task ReplaceBreakdownsAsync(long accountId, DateOnly day, IReadOnlyList<SocialAccountBreakdown> rows, CancellationToken cancellationToken = default)
    {
        db.SocialAccountBreakdowns.RemoveRange(
            await db.SocialAccountBreakdowns.Where(b => b.AccountId == accountId && b.Day == day).ToListAsync(cancellationToken));
        db.SocialAccountBreakdowns.AddRange(rows);
    }

    public async Task<DateOnly?> LatestAudienceDayAsync(long accountId, CancellationToken cancellationToken = default)
        => await db.SocialAudienceSnapshots.Where(s => s.AccountId == accountId).MaxAsync(s => (DateOnly?)s.Day, cancellationToken);

    public void Add(SocialAudienceSnapshot snapshot) => db.SocialAudienceSnapshots.Add(snapshot);

    public async Task<IReadOnlyList<SocialAudienceSnapshot>> LatestAudienceAsync(DateOnly upTo, CancellationToken cancellationToken = default)
        => await db.SocialAudienceSnapshots.AsNoTracking()
            .Where(s => s.Day == db.SocialAudienceSnapshots.Where(o => o.AccountId == s.AccountId && o.Day <= upTo).Max(o => (DateOnly?)o.Day))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SocialAccountBreakdown>> BreakdownsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
        => await db.SocialAccountBreakdowns.AsNoTracking()
            .Where(b => b.Day >= from && b.Day <= to)
            .OrderBy(b => b.Day)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SocialPost>> PublishedPostsAsync(DateTime fromUtc, DateTime toUtc, int take, CancellationToken cancellationToken = default)
        => await db.SocialPosts.AsNoTracking()
            .Where(p => p.DeletedAt == null
                && p.Targets.Any(t => t.Status == SocialTargetStatus.Published && t.PublishedAt >= fromUtc && t.PublishedAt < toUtc))
            .Include(p => p.Media.OrderBy(m => m.Position)).ThenInclude(m => m.Asset)
            .Include(p => p.Targets.OrderBy(t => t.Id)).ThenInclude(t => t.Account)
            .AsSplitQuery()
            .OrderByDescending(p => p.PublishedAt).ThenByDescending(p => p.Id)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<long, SocialPostMetric>> LatestPostMetricsAsync(
        IReadOnlyCollection<long> targetIds, CancellationToken cancellationToken = default)
        => (await PostMetricsAsync(targetIds, cancellationToken)).ToDictionary(g => g.Key, g => g.Last());

    public async Task<ILookup<long, SocialPostMetric>> PostMetricsAsync(IReadOnlyCollection<long> targetIds, CancellationToken cancellationToken = default)
        => (await (from metric in db.SocialPostMetrics.AsNoTracking()
                   join item in db.SocialPublishedItems.AsNoTracking() on metric.ItemId equals item.Id
                   where item.TargetId != null && targetIds.Contains(item.TargetId.Value)
                   orderby metric.Day
                   select new { TargetId = item.TargetId!.Value, Metric = metric })
                .ToListAsync(cancellationToken))
            .ToLookup(x => x.TargetId, x => x.Metric);

    public async Task<IReadOnlyList<SocialItemHistory>> ItemHistoriesAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
    {
        var items = await db.SocialPublishedItems.AsNoTracking()
            .Where(i => i.PublishedAt >= fromUtc && i.PublishedAt < toUtc)
            .Select(i => new
            {
                i.Id, i.TargetId, i.AccountId, i.Format, i.PublishedAt,
                Boosted = i.Boosted || db.SocialAdCampaigns.Any(c => c.ItemId == i.Id || (i.TargetId != null && c.TargetId == i.TargetId)),
            })
            .ToListAsync(cancellationToken);
        var readings = (await db.SocialPostMetrics.AsNoTracking()
                .Where(m => db.SocialPublishedItems.Any(i => i.Id == m.ItemId && i.PublishedAt >= fromUtc && i.PublishedAt < toUtc))
                .OrderBy(m => m.Day)
                .ToListAsync(cancellationToken))
            .ToLookup(m => m.ItemId);
        return items
            .Select(i => new SocialItemHistory(i.Id, i.TargetId, i.AccountId, i.Format, i.Boosted, i.PublishedAt, readings[i.Id].ToList()))
            .ToList();
    }

    public async Task<IReadOnlyList<SocialAccountMetric>> AccountMetricsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
        => await db.SocialAccountMetrics.AsNoTracking()
            .Where(m => m.Day >= from && m.Day <= to)
            .OrderBy(m => m.Day)
            .ToListAsync(cancellationToken);

    public async Task<DateTime?> LastReadAtAsync(CancellationToken cancellationToken = default)
    {
        var accounts = await db.SocialAccountMetrics.AsNoTracking().MaxAsync(m => (DateTime?)m.FetchedAt, cancellationToken);
        var posts = await db.SocialPostMetrics.AsNoTracking().MaxAsync(m => (DateTime?)m.FetchedAt, cancellationToken);
        return accounts is null ? posts : posts is null ? accounts : accounts > posts ? accounts : posts;
    }

    public async Task<IReadOnlyList<SocialMetricCheck>> MetricChecksAsync(bool forUpdate = false, CancellationToken cancellationToken = default)
        => await (forUpdate ? db.SocialMetricChecks : db.SocialMetricChecks.AsNoTracking()).ToListAsync(cancellationToken);

    public void Add(SocialMetricCheck check) => db.SocialMetricChecks.Add(check);
}
