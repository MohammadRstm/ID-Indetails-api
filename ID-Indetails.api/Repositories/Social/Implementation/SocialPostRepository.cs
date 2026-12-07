using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Social.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.Social.Implementation;

public sealed class SocialPostRepository(IdIndetailsDbContext db) : ISocialPostRepository
{
    public void Add(SocialPost post) => db.SocialPosts.Add(post);

    public Task<SocialPost?> GetAsync(long id, bool forUpdate = false, CancellationToken cancellationToken = default)
        => Whole(forUpdate ? db.SocialPosts : db.SocialPosts.AsNoTracking())
            .SingleOrDefaultAsync(p => p.Id == id && p.DeletedAt == null, cancellationToken);

    public async Task<(IReadOnlyList<SocialPost> Items, int Total)> ListAsync(SocialPostFilter filter, CancellationToken cancellationToken = default)
    {
        var posts = db.SocialPosts.AsNoTracking().Where(p => p.DeletedAt == null);
        if (filter.Status is { } status)
        {
            posts = posts.Where(p => p.Status == status);
        }

        if (filter.CampaignId is { } campaignId)
        {
            posts = posts.Where(p => p.CampaignId == campaignId);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();
            posts = posts.Where(p => p.Caption.Contains(term) || p.Targets.Any(t => t.Caption != null && t.Caption.Contains(term)));
        }

        if (filter.Platform is { } platform)
        {
            posts = posts.Where(p => p.Targets.Any(t => t.Account.Platform == platform));
        }

        if (filter.From is { } from)
        {
            posts = posts.Where(p => p.ScheduledAt >= from);
        }

        if (filter.To is { } to)
        {
            posts = posts.Where(p => p.ScheduledAt < to);
        }

        var total = await posts.CountAsync(cancellationToken);
        var items = await Whole(posts)
            .OrderByDescending(p => p.UpdatedAt).ThenByDescending(p => p.Id)
            .Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize)
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public async Task<IReadOnlyDictionary<long, string>> NamesAsync(IReadOnlyCollection<long> userIds, CancellationToken cancellationToken = default)
        => await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => (u.FirstName + " " + u.LastName).Trim(), cancellationToken);

    public async Task<IReadOnlyList<string>> PillarsAsync(CancellationToken cancellationToken = default)
        => await db.SocialPosts.AsNoTracking().Where(p => p.DeletedAt == null && p.Pillar != null)
            .GroupBy(p => p.Pillar!)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .Select(g => g.Key)
            .Take(30)
            .ToListAsync(cancellationToken);

    public void Remove(SocialPostMedia media) => db.SocialPostMedia.Remove(media);

    public void Remove(SocialPostTarget target) => db.SocialPostTargets.Remove(target);

    public void Remove(SocialRender render) => db.SocialRenders.Remove(render);

    public Task LockAsync(long id, CancellationToken cancellationToken = default)
        => db.Database.ExecuteSqlAsync($"SELECT `id` FROM `social_posts` WHERE `id` = {id} FOR UPDATE", cancellationToken);

    public async Task<IReadOnlyList<SocialDuePost>> DueAsync(DateTime now, CancellationToken cancellationToken = default)
        => await db.SocialPosts.AsNoTracking()
            // a post scheduled through Proton has no approver yet: it waits for someone who publishes (S11)
            .Where(p => p.DeletedAt == null && p.Status == SocialPostStatus.Scheduled && p.ScheduledAt <= now && p.ApprovedById != null)
            .OrderBy(p => p.ScheduledAt)
            .Select(p => new SocialDuePost(p.Id, p.ScheduledAt!.Value))
            .ToListAsync(cancellationToken);

    public async Task<bool> StartAsync(long id, SocialPostStatus status, DateTime now, CancellationToken cancellationToken = default)
    {
        var due = db.SocialPosts.Where(p => p.Id == id && p.DeletedAt == null && p.Status == SocialPostStatus.Scheduled && p.ScheduledAt <= now && p.ApprovedById != null);
        var started = status == SocialPostStatus.Publishing
            ? await due.ExecuteUpdateAsync(set => set.SetProperty(p => p.Status, status), cancellationToken)
            : await due.ExecuteUpdateAsync(set => set.SetProperty(p => p.Status, status).SetProperty(p => p.PublishedAt, now), cancellationToken);
        return started == 1;
    }

    public Task MissTargetsAsync(long postId, string note, CancellationToken cancellationToken = default)
        => db.SocialPostTargets
            .Where(t => t.PostId == postId && t.Status == SocialTargetStatus.Pending)
            .ExecuteUpdateAsync(
                set => set.SetProperty(t => t.Status, SocialTargetStatus.Missed).SetProperty(t => t.ErrorMessage, note),
                cancellationToken);

    public async Task<IReadOnlyList<SocialPost>> CalendarAsync(DateTime fromUtc, DateTime toUtc, int take, CancellationToken cancellationToken = default)
        => await Listed(db.SocialPosts.AsNoTracking()
                .Where(p => p.DeletedAt == null
                    && (((p.Status == SocialPostStatus.Published || p.Status == SocialPostStatus.PartlyPublished || p.Status == SocialPostStatus.Failed)
                            && (p.PublishedAt ?? p.ScheduledAt) >= fromUtc && (p.PublishedAt ?? p.ScheduledAt) < toUtc)
                        || ((p.Status == SocialPostStatus.Draft || p.Status == SocialPostStatus.AwaitingApproval
                                || p.Status == SocialPostStatus.Scheduled || p.Status == SocialPostStatus.Publishing)
                            && p.ScheduledAt >= fromUtc && p.ScheduledAt < toUtc))))
            .OrderBy(p => p.ScheduledAt).ThenBy(p => p.Id)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SocialPost>> GridUpcomingAsync(int take, CancellationToken cancellationToken = default)
        => await Listed(OnInstagramFeed()
                .Where(p => p.ScheduledAt != null
                    && (p.Status == SocialPostStatus.AwaitingApproval || p.Status == SocialPostStatus.Scheduled || p.Status == SocialPostStatus.Publishing)))
            .OrderByDescending(p => p.ScheduledAt).ThenByDescending(p => p.Id)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SocialPost>> GridPublishedAsync(int take, CancellationToken cancellationToken = default)
        => await Listed(OnInstagramFeed()
                .Where(p => p.Targets.Any(t => t.Placement == SocialPlacement.Feed && t.Status == SocialTargetStatus.Published
                    && t.Account.Platform == SocialPlatform.Instagram)))
            .OrderByDescending(p => p.PublishedAt).ThenByDescending(p => p.Id)
            .Take(take)
            .ToListAsync(cancellationToken);

    private IQueryable<SocialPost> OnInstagramFeed()
        => db.SocialPosts.AsNoTracking()
            .Where(p => p.DeletedAt == null && p.Media.Any()
                && p.Targets.Any(t => t.Placement == SocialPlacement.Feed && t.Account.Platform == SocialPlatform.Instagram));

    /// <summary>What a list or a calendar shows of a post: its pictures' library items and its targets' accounts.</summary>
    private static IQueryable<SocialPost> Listed(IQueryable<SocialPost> posts)
        => posts
            .Include(p => p.Media.OrderBy(m => m.Position)).ThenInclude(m => m.Asset)
            .Include(p => p.Targets.OrderBy(t => t.Id)).ThenInclude(t => t.Account)
            .AsSplitQuery();

    public async Task<long?> NextTargetAsync(DateTime now, CancellationToken cancellationToken = default)
        => await (from target in db.SocialPostTargets.AsNoTracking()
                  join post in db.SocialPosts.AsNoTracking() on target.PostId equals post.Id
                  where target.Status == SocialTargetStatus.Pending && post.Status == SocialPostStatus.Publishing && post.DeletedAt == null
                      && (target.NextAttemptAt == null || target.NextAttemptAt <= now)
                  orderby post.ScheduledAt, target.Id
                  select (long?)target.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<long>> StaleTargetsAsync(DateTime startedBefore, CancellationToken cancellationToken = default)
        => await db.SocialPostTargets.AsNoTracking()
            .Where(t => t.Status == SocialTargetStatus.Publishing && t.PublishingStartedAt < startedBefore)
            .OrderBy(t => t.Id)
            .Select(t => t.Id)
            .ToListAsync(cancellationToken);

    public async Task<bool> ClaimTargetAsync(long targetId, DateTime now, CancellationToken cancellationToken = default)
        => await db.SocialPostTargets
            .Where(t => t.Id == targetId && t.Status == SocialTargetStatus.Pending)
            .ExecuteUpdateAsync(
                set => set.SetProperty(t => t.Status, SocialTargetStatus.Publishing).SetProperty(t => t.PublishingStartedAt, now),
                cancellationToken) == 1;

    public async Task<SocialPostTarget?> GetTargetAsync(long targetId, CancellationToken cancellationToken = default)
    {
        var target = await db.SocialPostTargets.Include(t => t.Account).SingleOrDefaultAsync(t => t.Id == targetId, cancellationToken);
        if (target is not null)
        {
            // the post comes whole, so the same tracked target sits among its targets
            await Whole(db.SocialPosts).SingleAsync(p => p.Id == target.PostId, cancellationToken);
        }

        return target;
    }

    public async Task<IReadOnlyDictionary<long, SocialAssetUse>> AssetUsesAsync(IReadOnlyCollection<long> assetIds, CancellationToken cancellationToken = default)
    {
        var uses = await (from media in db.SocialPostMedia.AsNoTracking()
                          join post in db.SocialPosts.AsNoTracking() on media.PostId equals post.Id
                          where assetIds.Contains(media.AssetId) && post.DeletedAt == null
                          group post by media.AssetId into byAsset
                          select new
                          {
                              AssetId = byAsset.Key,
                              // a post that hasn't finished going out keeps its pictures in use
                              Open = byAsset.Count(p => p.Status == SocialPostStatus.Draft || p.Status == SocialPostStatus.AwaitingApproval
                                  || p.Status == SocialPostStatus.Scheduled || p.Status == SocialPostStatus.Publishing),
                              LastPublishedAt = byAsset.Max(p => p.PublishedAt),
                          })
            .ToListAsync(cancellationToken);
        return uses.ToDictionary(u => u.AssetId, u => new SocialAssetUse(u.AssetId, u.Open > 0, u.LastPublishedAt));
    }

    public async Task<IReadOnlyList<SocialRender>> RendersToClearAsync(DateTime publishedBefore, int take, CancellationToken cancellationToken = default)
        => await (from render in db.SocialRenders
                  join media in db.SocialPostMedia on render.PostMediaId equals media.Id
                  join post in db.SocialPosts on media.PostId equals post.Id
                  where (post.Status == SocialPostStatus.Published || post.Status == SocialPostStatus.PartlyPublished || post.Status == SocialPostStatus.Failed)
                      && post.PublishedAt != null && post.PublishedAt < publishedBefore
                  orderby render.Id
                  select render)
            .Take(take)
            .ToListAsync(cancellationToken);

    public Task<int> CountScheduledWithNoticeSinceAsync(long userId, DateTime since, CancellationToken cancellationToken = default)
        => db.SocialPosts.CountAsync(
            p => p.DeletedAt == null && p.Status == SocialPostStatus.Scheduled && p.ApprovedById == null
                && p.SubmittedById == userId && p.SubmittedAt >= since,
            cancellationToken);

    public async Task<long?> NextVideoRenderAsync(CancellationToken cancellationToken = default)
        => await (from render in db.SocialRenders
                  join media in db.SocialPostMedia on render.PostMediaId equals media.Id
                  join asset in db.SocialAssets on media.AssetId equals asset.Id
                  join post in db.SocialPosts on media.PostId equals post.Id
                  where render.SizeBytes == SocialVideoRules.BeingMade && asset.Kind == SocialAssetKind.Video && post.DeletedAt == null
                  orderby render.CreatedAt, render.Id
                  select (long?)render.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<SocialVideoToFit?> NextVideoToFitAsync(CancellationToken cancellationToken = default)
        => await (from media in db.SocialPostMedia
                  join asset in db.SocialAssets on media.AssetId equals asset.Id
                  join post in db.SocialPosts on media.PostId equals post.Id
                  where asset.Kind == SocialAssetKind.Video && asset.Status == SocialAssetStatus.Ready && asset.WorkingKey != null
                      && asset.Width > 0 && asset.Height > 0
                      // not 9:16, within the same hundredth SocialVideoRules.NeedsFitting allows
                      && Math.Abs((16 * asset.Width!.Value) - (9 * asset.Height!.Value)) * 100 > 16 * asset.Height!.Value
                      && post.DeletedAt == null
                      && (post.Status == SocialPostStatus.AwaitingApproval || post.Status == SocialPostStatus.Scheduled || post.Status == SocialPostStatus.Publishing)
                      && !db.SocialRenders.Any(r => r.PostMediaId == media.Id && r.Shape == SocialShape.Vertical)
                  orderby post.ScheduledAt, media.Id
                  select new SocialVideoToFit(post.Id, media.Id))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<SocialVideoJob?> GetVideoJobAsync(long renderId, CancellationToken cancellationToken = default)
        => await (from render in db.SocialRenders
                  join media in db.SocialPostMedia on render.PostMediaId equals media.Id
                  join asset in db.SocialAssets on media.AssetId equals asset.Id
                  where render.Id == renderId
                  select new SocialVideoJob(render.Id, media.PostId, render.StorageKey, render.DesignState, asset.WorkingKey, asset.DurationMs))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<SocialRender?> GetRenderAsync(long renderId, CancellationToken cancellationToken = default)
        => db.SocialRenders.SingleOrDefaultAsync(r => r.Id == renderId, cancellationToken);

    private static IQueryable<SocialPost> Whole(IQueryable<SocialPost> posts)
        => posts
            .Include(p => p.Media.OrderBy(m => m.Position)).ThenInclude(m => m.Asset)
            .Include(p => p.Media).ThenInclude(m => m.Renders)
            .Include(p => p.Targets.OrderBy(t => t.Id)).ThenInclude(t => t.Account)
            .AsSplitQuery();
}
