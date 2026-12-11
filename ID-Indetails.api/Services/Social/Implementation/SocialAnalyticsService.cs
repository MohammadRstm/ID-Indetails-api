using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// How the company's social media did (docs/social-media.md, "Analytics"), from the figures read into Hourline each
/// day. Nothing here asks a platform: only <see cref="RefreshAsync"/> does, and not more often than every few minutes.
/// </summary>
public sealed class SocialAnalyticsService(
    ISocialAnalyticsRepository analytics,
    ISocialRepository social,
    ISocialPostRepository posts,
    ISocialInsightsReader reader,
    ISocialAnalyticsWorkspaceService workspace,
    SocialAssetViews assets,
    IMemoryCache cache,
    IClock clock,
    IOptions<MetaOptions> meta) : ISocialAnalyticsService
{
    private const string RefreshedKey = "social:analytics:refreshed";

    /// <summary>How long a refresh holds: the platforms' own figures don't move faster, and their limits are shared with publishing.</summary>
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromMinutes(5);

    /// <summary>More posts than a year holds; a span with more shows its latest.</summary>
    private const int MaxPosts = 400;

    private const int CaptionLength = 160;

    public async Task<SocialAnalyticsResponse> GetAsync(SocialAnalyticsQuery query, CancellationToken cancellationToken = default)
    {
        var (from, to) = SocialAnalyticsRules.Range(query.From, query.To, clock.CompanyToday);
        var (fromUtc, toUtc) = (clock.CompanyDayStartUtc(from), clock.CompanyDayStartUtc(to.AddDays(1)));
        var expiresAt = assets.PreviewLinksExpireAt();
        var found = await analytics.PublishedPostsAsync(fromUtc, toUtc, MaxPosts, cancellationToken);
        var inSpan = found
            .SelectMany(p => p.Targets.Where(t => t.Status == SocialTargetStatus.Published && t.PublishedAt >= fromUtc && t.PublishedAt < toUtc).Select(t => (Post: p, Target: t)))
            .ToList();
        var latest = await analytics.LatestPostMetricsAsync(inSpan.Select(x => x.Target.Id).ToList(), cancellationToken);

        var rows = new List<SocialPostAnalyticsRowResponse>(inSpan.Count);
        foreach (var (post, target) in inSpan.OrderByDescending(x => x.Target.PublishedAt))
        {
            var first = post.Media.OrderBy(m => m.Position).FirstOrDefault()?.Asset;
            rows.Add(new SocialPostAnalyticsRowResponse(
                post.Id,
                target.Id,
                target.Account.Platform,
                target.Placement,
                target.PublishedAt!.Value,
                clock.ToCompanyDate(target.PublishedAt.Value),
                post.Caption.Length <= CaptionLength ? post.Caption : post.Caption[..CaptionLength],
                post.Pillar,
                first is null ? null : await assets.PreviewUrlAsync(first.ThumbKey, $"{first.Name}.webp", "image/webp", expiresAt, cancellationToken),
                target.Permalink,
                latest.TryGetValue(target.Id, out var reading) ? Figures(reading) : null));
        }

        var totals = rows.GroupBy(r => r.Platform).OrderBy(g => g.Key).Select(g => new SocialPlatformTotalsResponse(
            g.Key,
            g.Select(r => r.PostId).Distinct().Count(),
            g.Sum(r => r.Figures?.Reach ?? 0),
            g.Sum(r => r.Figures?.Views ?? 0),
            g.Sum(r => r.Figures?.Interactions ?? 0))).ToList();
        var top = rows.Where(r => r.Figures is { Interactions: > 0 })
            .OrderByDescending(r => r.Figures!.Interactions).ThenByDescending(r => r.Figures!.Reach ?? 0)
            .Take(SocialAnalyticsRules.TopPosts)
            .ToList();

        return new SocialAnalyticsResponse(
            from, to, meta.Value.Enabled, await analytics.LastReadAtAsync(cancellationToken),
            await AccountsAsync(from, to, cancellationToken), totals, rows, top, expiresAt);
    }

    public async Task<SocialPostAnalyticsResponse> GetPostAsync(long postId, CancellationToken cancellationToken = default)
    {
        var post = await posts.GetAsync(postId, cancellationToken: cancellationToken) ?? throw new NotFoundException(SocialPostChanges.NotFound);
        var published = post.Targets.Where(t => t.Status == SocialTargetStatus.Published).ToList();
        var history = await analytics.PostMetricsAsync(published.Select(t => t.Id).ToList(), cancellationToken);
        var (peers, items) = await workspace.PeersAsync(cancellationToken);
        var today = clock.CompanyToday;
        return new SocialPostAnalyticsResponse(
            post.Id,
            published.Select(t =>
            {
                var days = history[t.Id].OrderBy(m => m.Day).ToList();
                var latest = days.Count == 0 ? null : Figures(days[^1]);
                var item = items.GetValueOrDefault(t.Id);
                var format = item?.Format
                    ?? SocialAnalyticsRules.FormatOf(t.Placement, post.Media.Count, post.Media.Any(m => m.Asset.Kind == SocialAssetKind.Video));
                var age = t.PublishedAt is { } wentOut ? SocialAnalyticsRules.AgeDays(clock.ToCompanyDate(wentOut), today) : 0;
                var boosted = item?.Boosted ?? false;
                var against = boosted ? null : SocialInsightRules.AgainstUsual(latest?.Reach, peers.Usual(t.AccountId, format, item?.ItemId, age));
                var points = days.Select(SocialAnalyticsWorkspaceService.Point).ToList();
                return new SocialTargetAnalyticsResponse(
                    t.Id, t.Account.Platform, t.Placement, t.Permalink, t.PublishedAt,
                    latest,
                    days.Select(m => new SocialFiguresDayResponse(m.Day, Figures(m))).ToList(),
                    format,
                    boosted,
                    age,
                    latest is null ? null : SocialInsightRules.InteractionRate(latest.Interactions, latest.Reach),
                    SocialInsightRules.Standing(age, against),
                    against,
                    days.Count == 0 ? null : Detail(days[^1]),
                    SocialInsightRules.Checkpoints.Select(checkpoint =>
                    {
                        // its own point only once it has lived that long; the usual is drawn for every checkpoint
                        var own = age >= checkpoint ? SocialInsightRules.At(points, checkpoint) : null;
                        var usual = peers.Usual(t.AccountId, format, item?.ItemId, checkpoint);
                        return new SocialCurvePointResponse(checkpoint, own?.Reach, own?.Interactions, usual.Reach, usual.Sample);
                    }).ToList());
            }).ToList(),
            await analytics.LastReadAtAsync(cancellationToken));
    }

    public async Task<SocialAnalyticsRefreshResponse> RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (!meta.Value.Enabled)
        {
            throw new ServiceUnavailableException(ErrorCodes.SocialNotConfigured, SocialRules.NotConfiguredMessage);
        }

        if (cache.TryGetValue(RefreshedKey, out _))
        {
            throw new BusinessRuleException(ErrorCodes.SocialFiguresJustRead, "The figures were read a few minutes ago. Try again shortly.");
        }

        cache.Set(RefreshedKey, true, RefreshEvery);
        var read = await reader.ReadAsync(cancellationToken);
        return new SocialAnalyticsRefreshResponse(read, await analytics.LastReadAtAsync(cancellationToken));
    }

    private async Task<IReadOnlyList<SocialAccountAnalyticsResponse>> AccountsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var readings = (await analytics.AccountMetricsAsync(from, to, cancellationToken)).ToLookup(m => m.AccountId);
        return (await social.ListAccountsAsync(cancellationToken: cancellationToken))
            .Where(a => a.Status != SocialAccountStatus.Disconnected || readings.Contains(a.Id))
            .OrderBy(a => a.Platform)
            .Select(a =>
            {
                var days = readings[a.Id].OrderBy(m => m.Day).ToList();
                return new SocialAccountAnalyticsResponse(
                    a.Id,
                    a.Platform,
                    a.Name,
                    days.LastOrDefault(m => m.Followers is not null)?.Followers,
                    SocialAnalyticsRules.Change(days.Select(m => m.Followers).ToList()),
                    days.Any(m => m.Reach is not null) ? days.Sum(m => m.Reach ?? 0) : null,
                    days.Any(m => m.Views is not null) ? days.Sum(m => m.Views ?? 0) : null,
                    days.Where(m => m.Followers is not null).Select(m => new SocialFollowersPointResponse(m.Day, m.Followers!.Value)).ToList());
            })
            .ToList();
    }

    private static SocialFiguresDetailResponse Detail(SocialPostMetric m)
        => new(m.Reposts, m.ProfileVisits, m.Follows, m.LinkClicks, m.Clicks, m.Replies, m.NavForward, m.NavBack, m.NavExit, m.NavNext,
            m.WatchMsAvg, m.WatchMsTotal, m.SkipRate, m.Plays);

    internal static SocialFiguresResponse Figures(SocialPostMetric m)
        => new(m.Reach, m.Views, m.Likes, m.Comments, m.Shares, m.Saves, SocialAnalyticsRules.Interactions(m.Likes, m.Comments, m.Shares, m.Saves));
}
