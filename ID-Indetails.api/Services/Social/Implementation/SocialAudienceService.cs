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
/// The Audience and Publishing tabs of the Analytics workspace (docs/social-media.md, "Reading the figures"), from the
/// stored snapshots, splits and readings by the pure rules in <see cref="SocialAudienceRules"/> and
/// <see cref="SocialPublishingRules"/>. Nothing here asks a platform.
/// </summary>
public sealed class SocialAudienceService(
    ISocialAnalyticsRepository analytics,
    ISocialRepository social,
    IClock clock,
    IOptions<MetaOptions> meta) : ISocialAudienceService
{
    public async Task<SocialAudienceResponse> GetAudienceAsync(SocialAnalyticsQuery query, CancellationToken cancellationToken = default)
    {
        var (from, to) = SocialAnalyticsRules.Range(query.From, query.To, clock.CompanyToday);
        var snapshots = (await analytics.LatestAudienceAsync(to, cancellationToken)).ToLookup(s => s.AccountId);
        var splits = (await analytics.BreakdownsAsync(from, to, cancellationToken)).ToLookup(b => b.AccountId);
        var followers = (await analytics.AccountMetricsAsync(from, to, cancellationToken))
            .Where(m => m.Followers is not null)
            .GroupBy(m => m.AccountId)
            .ToDictionary(g => g.Key, g => g.Last().Followers);

        var accounts = (await AccountsAsync(query.Platform, cancellationToken))
            .Select(a =>
            {
                var mine = snapshots[a.Id].ToList();
                var day = mine.Count == 0 ? (DateOnly?)null : mine[0].Day;
                return new SocialAccountAudienceResponse(
                    a.Id, a.Platform, a.Name, followers.GetValueOrDefault(a.Id), SocialAudienceRules.FollowersNeeded, day,
                    SocialAudienceRules.NextSnapshot(day),
                    mine.GroupBy(s => s.Audience).OrderBy(g => g.Key).Select(Group).ToList(),
                    Discovery(splits[a.Id].ToList()));
            })
            .ToList();

        var lastReadAt = await analytics.LastReadAtAsync(cancellationToken);
        return new SocialAudienceResponse(from, to, meta.Value.Enabled, lastReadAt, SocialInsightRules.IsStale(lastReadAt, clock.UtcNow), accounts);
    }

    public async Task<SocialPublishingResponse> GetPublishingAsync(SocialAnalyticsQuery query, CancellationToken cancellationToken = default)
    {
        var (from, to) = SocialAnalyticsRules.Range(query.From, query.To, clock.CompanyToday);
        var today = clock.CompanyToday;
        var slotsFrom = to.AddDays(-SocialPublishingRules.SlotDays) < from ? to.AddDays(-SocialPublishingRules.SlotDays) : from;
        var histories = await analytics.ItemHistoriesAsync(clock.CompanyDayStartUtc(slotsFrom), clock.CompanyDayStartUtc(to.AddDays(1)), cancellationToken);
        var peers = new SocialPeers(histories.Select(SocialAnalyticsWorkspaceService.Peer));
        var byAccount = histories
            .Select(h =>
            {
                var day = clock.ToCompanyDate(h.PublishedAt);
                var age = SocialAnalyticsRules.AgeDays(day, today);
                // boosted and still-settling posts went out in their block, but say nothing of how the block does
                var against = h.Boosted || age < SocialInsightRules.SettlingDays
                    ? null
                    : SocialInsightRules.AgainstUsual(h.Readings.LastOrDefault()?.Reach, peers.Usual(h.AccountId, h.Format, h.ItemId, age));
                return (h.AccountId, Day: day, At: clock.ToCompanyTime(h.PublishedAt), Against: against);
            })
            .ToLookup(p => p.AccountId);
        // the week the span starts in needs the reading before it to say how followers moved
        var readings = (await analytics.AccountMetricsAsync(SocialPublishingRules.WeekStart(from).AddDays(-7), to, cancellationToken))
            .Where(m => m.Followers is not null)
            .ToLookup(m => m.AccountId);
        var spanDays = to.DayNumber - from.DayNumber + 1;

        var accounts = (await AccountsAsync(query.Platform, cancellationToken))
            .Select(a =>
            {
                var year = byAccount[a.Id].ToList();
                var slots = SocialPublishingRules.Slots(year.Select(p => (p.At, p.Against)));
                var days = year.Where(p => p.Day >= from && p.Day <= to).Select(p => p.Day).ToList();
                return new SocialAccountPublishingResponse(
                    a.Id, a.Platform, a.Name, year.Count(p => p.Against is not null),
                    slots.Select(Slot).ToList(),
                    SocialPublishingRules.Windows(slots).Select(Slot).ToList(),
                    new SocialConsistencyResponse(
                        days.Count, SocialPublishingRules.PostsPerWeek(days.Count, spanDays), SocialPublishingRules.LongestGapDays(days),
                        Weeks(from, to, days, readings[a.Id].ToList())));
            })
            .ToList();

        var lastReadAt = await analytics.LastReadAtAsync(cancellationToken);
        return new SocialPublishingResponse(
            from, to, slotsFrom, SocialPublishingRules.SlotHours, meta.Value.Enabled, lastReadAt, SocialInsightRules.IsStale(lastReadAt, clock.UtcNow), accounts);
    }

    private async Task<IReadOnlyList<SocialAccount>> AccountsAsync(SocialPlatform? platform, CancellationToken cancellationToken)
        => (await social.ListAccountsAsync(cancellationToken: cancellationToken))
            .Where(a => (platform is null || a.Platform == platform) && a.Status != SocialAccountStatus.Disconnected)
            .OrderBy(a => a.Platform)
            .ToList();

    private static SocialAudienceGroupResponse Group(IGrouping<SocialAudience, SocialAudienceSnapshot> group)
    {
        List<(string, long)> Of(SocialAudienceDimension dimension) => group.Where(s => s.Dimension == dimension).Select(s => (s.Key, s.Value)).ToList();
        return new SocialAudienceGroupResponse(
            group.Key,
            SocialAudienceRules.Top(Of(SocialAudienceDimension.Country)).Select(Share).ToList(),
            SocialAudienceRules.Top(Of(SocialAudienceDimension.City)).Select(Share).ToList(),
            SocialAudienceRules.AgeBands(Of(SocialAudienceDimension.AgeGender))
                .Select(b => new SocialAgeBandResponse(b.Band, b.Women, b.Men, b.Unknown, b.Share)).ToList());
    }

    private static SocialDiscoveryResponse? Discovery(IReadOnlyList<SocialAccountBreakdown> splits)
    {
        var follow = splits.Where(b => b.Dimension == SocialBreakdownDimension.FollowType).ToList();
        if (follow.Count == 0)
        {
            return null;
        }

        long? Of(IEnumerable<SocialAccountBreakdown> day, SocialBreakdownMetric metric, string key)
            => day.FirstOrDefault(b => b.Metric == metric && string.Equals(b.Key, key, StringComparison.OrdinalIgnoreCase))?.Value;
        var days = follow.GroupBy(b => b.Day).OrderBy(g => g.Key)
            .Select(g => new SocialDiscoveryDayResponse(
                g.Key,
                Of(g, SocialBreakdownMetric.Reach, SocialAudienceRules.Follower), Of(g, SocialBreakdownMetric.Reach, SocialAudienceRules.NonFollower),
                Of(g, SocialBreakdownMetric.Views, SocialAudienceRules.Follower), Of(g, SocialBreakdownMetric.Views, SocialAudienceRules.NonFollower)))
            .ToList();
        var byType = splits.Where(b => b is { Dimension: SocialBreakdownDimension.ContentType, Metric: SocialBreakdownMetric.Views })
            .GroupBy(b => b.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => (g.Key, g.Sum(b => b.Value)))
            .ToList();
        return new SocialDiscoveryResponse(
            days.Count,
            Split(SocialAudienceRules.Split(
                SocialAudienceRules.DailyAverage(days.Select(d => d.ReachFollowers)), SocialAudienceRules.DailyAverage(days.Select(d => d.ReachNonFollowers)))),
            Split(SocialAudienceRules.Split(SocialInsightRules.Sum(days.Select(d => d.ViewsFollowers)), SocialInsightRules.Sum(days.Select(d => d.ViewsNonFollowers)))),
            SocialAudienceRules.Top(byType).Select(Share).ToList(),
            days);
    }

    private static List<SocialWeekResponse> Weeks(DateOnly from, DateOnly to, IReadOnlyList<DateOnly> postDays, IReadOnlyList<SocialAccountMetric> readings)
    {
        var weeks = new List<SocialWeekResponse>();
        for (var start = SocialPublishingRules.WeekStart(from); start <= to; start = start.AddDays(7))
        {
            var end = start.AddDays(6);
            var before = readings.LastOrDefault(m => m.Day < start)?.Followers;
            var after = readings.LastOrDefault(m => m.Day >= start && m.Day <= end)?.Followers;
            weeks.Add(new SocialWeekResponse(start, postDays.Count(d => d >= start && d <= end), after - before));
        }

        return weeks;
    }

    private static SocialShareResponse Share(SocialShare share) => new(share.Key, share.Value, share.Share);

    private static SocialFollowSplitResponse Split(SocialFollowSplit split) => new(split.Followers, split.NonFollowers, split.NonFollowerShare);

    private static SocialSlotResponse Slot(SocialSlot slot) => new(slot.Weekday, slot.Hour, slot.Posts, slot.Sample, slot.MedianAgainstUsual, slot.Confidence);
}
