using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// The Overview and Content tabs of the Analytics workspace (docs/social-media.md, "Reading the figures"). Every figure
/// is worked out here from the stored readings, by the pure rules in <see cref="SocialInsightRules"/>; the client and
/// Proton only show them.
/// </summary>
public sealed class SocialAnalyticsWorkspaceService(
    ISocialAnalyticsRepository analytics,
    ISocialRepository social,
    ISocialCampaignRepository campaigns,
    SocialAssetViews assets,
    IClock clock,
    IOptions<MetaOptions> meta) : ISocialAnalyticsWorkspaceService
{
    /// <summary>More posts than a year holds; a span with more shows its latest.</summary>
    private const int MaxPosts = 400;

    private const int CaptionLength = 160;

    public async Task<SocialOverviewResponse> GetOverviewAsync(SocialAnalyticsQuery query, CancellationToken cancellationToken = default)
    {
        var (from, to) = SocialAnalyticsRules.Range(query.From, query.To, clock.CompanyToday);
        var (previousFrom, previousTo) = SocialInsightRules.Previous(from, to);
        var expiresAt = assets.PreviewLinksExpireAt();
        // one look covers both spans; the cards of the earlier one feed only its totals
        var cards = await CardsAsync(previousFrom, to, query.Platform, expiresAt, cancellationToken);
        var (now, before) = (cards.Where(c => c.Card.Day >= from).ToList(), cards.Where(c => c.Card.Day < from).ToList());
        var readings = (await analytics.AccountMetricsAsync(previousFrom.AddDays(-1), to, cancellationToken)).ToLookup(m => m.AccountId);
        var spanDays = to.DayNumber - from.DayNumber + 1;

        var platforms = (await social.ListAccountsAsync(cancellationToken: cancellationToken))
            .Where(a => (query.Platform is null || a.Platform == query.Platform) && (a.Status != SocialAccountStatus.Disconnected || readings.Contains(a.Id)))
            .OrderBy(a => a.Platform)
            .Select(a =>
            {
                var all = readings[a.Id].OrderBy(m => m.Day).ToList();
                var (days, earlier) = (all.Where(m => m.Day >= from).ToList(), all.Where(m => m.Day >= previousFrom && m.Day < from).ToList());
                var (mine, minePrevious) = (now.Where(c => c.AccountId == a.Id).ToList(), before.Where(c => c.AccountId == a.Id).ToList());
                var (reach, kind) = SocialInsightRules.Reach(spanDays, days.Select(m => m.Reach).ToList(), days.LastOrDefault()?.Reach7d, days.LastOrDefault()?.Reach28d);
                // the span before is read the same way, so like is set beside like
                var reachBefore = kind == SocialReachKind.Period
                    ? spanDays == 7 ? earlier.LastOrDefault()?.Reach7d : earlier.LastOrDefault()?.Reach28d
                    : SocialInsightRules.Reach(0, earlier.Select(m => m.Reach).ToList(), null, null).Reach;
                var (rates, ratesBefore) = (Rates(mine), Rates(minePrevious));
                return new SocialPlatformOverviewResponse(
                    a.Id, a.Platform, a.Name,
                    Kpi(days.LastOrDefault(m => m.Followers is not null)?.Followers, earlier.LastOrDefault(m => m.Followers is not null)?.Followers),
                    Kpi(reach, reachBefore),
                    kind,
                    Kpi(SocialInsightRules.Sum(days.Select(m => m.Views)), SocialInsightRules.Sum(earlier.Select(m => m.Views))),
                    Kpi(Interactions(mine), Interactions(minePrevious)),
                    Kpi(SocialInsightRules.Median(rates), SocialInsightRules.Median(ratesBefore)),
                    rates.Count,
                    SocialInsightRules.Confidence(rates.Count),
                    Kpi(mine.Count, minePrevious.Count),
                    Days(from, to, all, mine));
            })
            .ToList();

        var (best, weakest) = BestAndWeakest(now.Select(c => c.Card).ToList());
        var lastReadAt = await analytics.LastReadAtAsync(cancellationToken);
        return new SocialOverviewResponse(
            from, to, previousFrom, previousTo, meta.Value.Enabled, lastReadAt, SocialInsightRules.IsStale(lastReadAt, clock.UtcNow),
            platforms, best, weakest, expiresAt);
    }

    public async Task<SocialContentResponse> GetContentAsync(SocialAnalyticsQuery query, CancellationToken cancellationToken = default)
    {
        var (from, to) = SocialAnalyticsRules.Range(query.From, query.To, clock.CompanyToday);
        var expiresAt = assets.PreviewLinksExpireAt();
        var cards = (await CardsAsync(from, to, query.Platform, expiresAt, cancellationToken)).Select(c => c.Card).ToList();
        var lastReadAt = await analytics.LastReadAtAsync(cancellationToken);
        return new SocialContentResponse(
            from, to, meta.Value.Enabled, lastReadAt, SocialInsightRules.IsStale(lastReadAt, clock.UtcNow),
            cards.GroupBy(c => (c.Platform, c.Format)).OrderBy(g => g.Key.Platform).ThenBy(g => g.Key.Format)
                .Select(g =>
                {
                    var (reach, views, rate, sample) = Compared(g.ToList());
                    return new SocialFormatPerformanceResponse(g.Key.Platform, g.Key.Format, g.Count(), reach, views, rate, sample, SocialInsightRules.Confidence(sample));
                })
                .ToList(),
            cards.GroupBy(c => (c.Platform, c.Pillar)).OrderBy(g => g.Key.Platform).ThenBy(g => g.Key.Pillar is null).ThenBy(g => g.Key.Pillar)
                .Select(g =>
                {
                    var (reach, views, rate, sample) = Compared(g.ToList());
                    return new SocialPillarPerformanceResponse(g.Key.Platform, g.Key.Pillar, g.Count(), reach, views, rate, sample, SocialInsightRules.Confidence(sample));
                })
                .ToList(),
            cards, expiresAt);
    }

    public async Task<SocialCampaignAnalyticsResponse> GetCampaignsAsync(SocialAnalyticsQuery query, CancellationToken cancellationToken = default)
    {
        var content = await GetContentAsync(query, cancellationToken);
        var rows = content.Posts
            .GroupBy(c => c.CampaignId)
            .Select(g =>
            {
                var posts = g.ToList();
                var (reach, _, rate, sample) = Compared(posts);
                var against = Comparable(posts).Where(c => c.AgainstUsual is not null).Select(c => c.AgainstUsual!.Value).ToList();
                return new SocialCampaignPerformanceResponse(
                    g.Key, posts[0].CampaignName, posts.Count, posts.Count(c => c.Boosted), posts.Min(c => c.Day), posts.Max(c => c.Day),
                    reach,
                    posts.Any(c => c.Figures is not null) ? posts.Sum(c => c.Figures?.Interactions ?? 0) : null,
                    rate, SocialInsightRules.Median(against), sample, SocialInsightRules.Confidence(sample),
                    BestAndWeakest(posts).Best, posts);
            })
            // named campaigns first, the one with the most out leading; the posts in no campaign last
            .OrderBy(r => r.CampaignId is null).ThenByDescending(r => r.PostsOut).ThenBy(r => r.Name)
            .ToList();
        return new SocialCampaignAnalyticsResponse(content.From, content.To, content.Configured, content.LastReadAt, content.Stale, rows, content.LinksExpireAt);
    }

    public async Task<(SocialPeers Peers, IReadOnlyDictionary<long, SocialItemHistory> ByTarget)> PeersAsync(CancellationToken cancellationToken = default)
    {
        var histories = await analytics.ItemHistoriesAsync(
            clock.CompanyDayStartUtc(clock.CompanyToday.AddDays(-SocialInsightRules.PeerDays)), clock.UtcNow, cancellationToken);
        return (new SocialPeers(histories.Select(Peer)), ByTarget(histories));
    }

    private sealed record Found(long AccountId, SocialPostCardResponse Card);

    /// <summary>Each place that went out in the span as a card, newest first, set against posts like it of the year before.</summary>
    private async Task<IReadOnlyList<Found>> CardsAsync(
        DateOnly from, DateOnly to, SocialPlatform? platform, DateTime expiresAt, CancellationToken cancellationToken)
    {
        var today = clock.CompanyToday;
        var (fromUtc, toUtc) = (clock.CompanyDayStartUtc(from), clock.CompanyDayStartUtc(to.AddDays(1)));
        var peersFrom = to.AddDays(-SocialInsightRules.PeerDays) < from ? to.AddDays(-SocialInsightRules.PeerDays) : from;
        var histories = await analytics.ItemHistoriesAsync(clock.CompanyDayStartUtc(peersFrom), toUtc, cancellationToken);
        var (peers, byTarget) = (new SocialPeers(histories.Select(Peer)), ByTarget(histories));
        var posts = await analytics.PublishedPostsAsync(fromUtc, toUtc, MaxPosts, cancellationToken);
        var names = await campaigns.NamesAsync(posts.Where(p => p.CampaignId is not null).Select(p => p.CampaignId!.Value).Distinct().ToList(), cancellationToken);

        var found = new List<Found>();
        foreach (var (post, target) in posts
            .SelectMany(p => p.Targets
                .Where(t => t.Status == SocialTargetStatus.Published && t.PublishedAt >= fromUtc && t.PublishedAt < toUtc
                    && (platform is null || t.Account.Platform == platform))
                .Select(t => (Post: p, Target: t)))
            .OrderByDescending(x => x.Target.PublishedAt))
        {
            var media = post.Media.OrderBy(m => m.Position).ToList();
            var first = media.FirstOrDefault()?.Asset;
            var item = byTarget.GetValueOrDefault(target.Id);
            var format = item?.Format ?? SocialAnalyticsRules.FormatOf(target.Placement, media.Count, media.Any(m => m.Asset.Kind == SocialAssetKind.Video));
            var day = clock.ToCompanyDate(target.PublishedAt!.Value);
            var age = SocialAnalyticsRules.AgeDays(day, today);
            var latest = item?.Readings.LastOrDefault();
            var figures = latest is null ? null : SocialAnalyticsService.Figures(latest);
            var boosted = item?.Boosted ?? false;
            var usual = peers.Usual(target.AccountId, format, item?.ItemId, age);
            var against = boosted ? null : SocialInsightRules.AgainstUsual(figures?.Reach, usual);
            found.Add(new Found(target.AccountId, new SocialPostCardResponse(
                post.Id, target.Id, target.Account.Platform, target.Placement, format, target.PublishedAt.Value, day, age,
                post.Caption.Length <= CaptionLength ? post.Caption : post.Caption[..CaptionLength],
                post.Pillar,
                post.CampaignId,
                post.CampaignId is { } campaign ? names.GetValueOrDefault(campaign) : null,
                first is null ? null : await assets.PreviewUrlAsync(first.ThumbKey, $"{first.Name}.webp", "image/webp", expiresAt, cancellationToken),
                target.Permalink,
                boosted,
                figures,
                figures is null ? null : SocialInsightRules.InteractionRate(figures.Interactions, figures.Reach),
                SocialInsightRules.Standing(age, against),
                against,
                usual.Reach,
                usual.Sample)));
        }

        return found;
    }

    internal static SocialPeer Peer(SocialItemHistory item)
        => new(item.ItemId, item.AccountId, item.Format, item.Boosted, item.Readings.Select(Point).ToList());

    internal static SocialReadingPoint Point(SocialPostMetric m)
        => new(m.AgeDays ?? 0, m.Reach, m.Views, SocialAnalyticsRules.Interactions(m.Likes, m.Comments, m.Shares, m.Saves));

    private static IReadOnlyDictionary<long, SocialItemHistory> ByTarget(IEnumerable<SocialItemHistory> histories)
        => histories.Where(h => h.TargetId is not null).ToDictionary(h => h.TargetId!.Value);

    /// <summary>The posts a comparison may stand on: read, out long enough to have settled a little, and never boosted.</summary>
    private static IEnumerable<SocialPostCardResponse> Comparable(IEnumerable<SocialPostCardResponse> cards)
        => cards.Where(c => c is { Boosted: false, Figures: not null, AgeDays: >= SocialInsightRules.SettlingDays });

    private static List<decimal> Rates(IEnumerable<Found> cards)
        => Comparable(cards.Select(c => c.Card)).Where(c => c.InteractionRate is not null).Select(c => c.InteractionRate!.Value).ToList();

    private static long? Interactions(IReadOnlyList<Found> cards)
        => cards.Any(c => c.Card.Figures is not null) ? cards.Sum(c => c.Card.Figures?.Interactions ?? 0) : null;

    private static (long? Reach, long? Views, decimal? Rate, int Sample) Compared(IReadOnlyList<SocialPostCardResponse> cards)
    {
        var compared = Comparable(cards).ToList();
        return (
            SocialInsightRules.Median(compared.Where(c => c.Figures!.Reach is not null).Select(c => c.Figures!.Reach!.Value)),
            SocialInsightRules.Median(compared.Where(c => c.Figures!.Views is not null).Select(c => c.Figures!.Views!.Value)),
            SocialInsightRules.Median(compared.Where(c => c.InteractionRate is not null).Select(c => c.InteractionRate!.Value)),
            compared.Count);
    }

    /// <summary>
    /// The post furthest above its usual and the one furthest below. While too few posts say what usual is, the
    /// interaction rate decides instead: it is the one figure that can be set side by side across platforms.
    /// </summary>
    private static (SocialPostCardResponse? Best, SocialPostCardResponse? Weakest) BestAndWeakest(IReadOnlyList<SocialPostCardResponse> cards)
    {
        var comparable = Comparable(cards).ToList();
        var ranked = comparable.Where(c => c.AgainstUsual is not null).OrderByDescending(c => c.AgainstUsual).ThenByDescending(c => c.PublishedAt).ToList();
        if (ranked.Count == 0)
        {
            ranked = comparable.Where(c => c.InteractionRate is not null).OrderByDescending(c => c.InteractionRate).ThenByDescending(c => c.PublishedAt).ToList();
        }

        return (ranked.FirstOrDefault(), ranked.Count > 1 ? ranked[^1] : null);
    }

    private static List<SocialOverviewDayResponse> Days(DateOnly from, DateOnly to, IReadOnlyList<SocialAccountMetric> readings, IReadOnlyList<Found> cards)
    {
        var byDay = readings.ToDictionary(m => m.Day);
        var posts = cards.GroupBy(c => c.Card.Day).ToDictionary(g => g.Key, g => g.Count());
        var days = new List<SocialOverviewDayResponse>();
        // the reading before the span's first day lets that day say how it moved too
        var followersBefore = readings.LastOrDefault(m => m.Day < from && m.Followers is not null)?.Followers;
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var reading = byDay.GetValueOrDefault(day);
            days.Add(new SocialOverviewDayResponse(
                day, reading?.Followers, reading?.Followers is { } followers && followersBefore is { } last ? followers - last : null,
                reading?.Reach, reading?.Views, posts.GetValueOrDefault(day)));
            followersBefore = reading?.Followers ?? followersBefore;
        }

        return days;
    }

    private static SocialKpiResponse Kpi(decimal? value, decimal? previous)
        => new(value, previous, value - previous, SocialInsightRules.ChangePercent(value, previous));
}
