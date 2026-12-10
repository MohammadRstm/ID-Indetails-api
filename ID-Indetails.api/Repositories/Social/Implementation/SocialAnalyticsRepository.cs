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

    public Task<SocialPostMetric?> GetPostMetricAsync(long targetId, DateOnly day, CancellationToken cancellationToken = default)
        => db.SocialPostMetrics.SingleOrDefaultAsync(m => m.TargetId == targetId && m.Day == day, cancellationToken);

    public Task<SocialAccountMetric?> GetAccountMetricAsync(long accountId, DateOnly day, CancellationToken cancellationToken = default)
        => db.SocialAccountMetrics.SingleOrDefaultAsync(m => m.AccountId == accountId && m.Day == day, cancellationToken);

    public void Add(SocialPostMetric metric) => db.SocialPostMetrics.Add(metric);

    public void Add(SocialAccountMetric metric) => db.SocialAccountMetrics.Add(metric);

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
    {
        var readings = await db.SocialPostMetrics.AsNoTracking().Where(m => targetIds.Contains(m.TargetId)).ToListAsync(cancellationToken);
        return readings.GroupBy(m => m.TargetId).ToDictionary(g => g.Key, g => g.MaxBy(m => m.Day)!);
    }

    public async Task<IReadOnlyList<SocialPostMetric>> PostMetricsAsync(IReadOnlyCollection<long> targetIds, CancellationToken cancellationToken = default)
        => await db.SocialPostMetrics.AsNoTracking()
            .Where(m => targetIds.Contains(m.TargetId))
            .OrderBy(m => m.Day)
            .ToListAsync(cancellationToken);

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
