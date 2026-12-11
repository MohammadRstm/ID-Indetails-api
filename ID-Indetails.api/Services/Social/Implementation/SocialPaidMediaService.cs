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
/// The Paid media tab of the Analytics workspace (docs/social-media.md, "Campaigns and paid media"), from the ad
/// account's stored days and their splits by the pure rules in <see cref="SocialPaidRules"/>. Nothing here asks Meta.
/// </summary>
public sealed class SocialPaidMediaService(
    ISocialAdsRepository ads,
    ISocialAnalyticsRepository analytics,
    ISocialRepository social,
    IClock clock,
    IOptions<MetaOptions> meta,
    IOptions<SocialAdsOptions> options) : ISocialPaidMediaService
{
    public async Task<SocialPaidResponse> GetAsync(SocialAnalyticsQuery query, CancellationToken cancellationToken = default)
    {
        var (from, to) = SocialAnalyticsRules.Range(query.From, query.To, clock.CompanyToday);
        var (previousFrom, previousTo) = SocialInsightRules.Previous(from, to);
        var campaigns = (await ads.ListCampaignsAsync(cancellationToken: cancellationToken))
            .Where(c => query.Platform is null || c.Target is null || c.Target.Account.Platform == query.Platform)
            .ToList();
        var byId = campaigns.ToDictionary(c => c.Id);
        var days = (await ads.MetricsAsync(previousFrom, to, cancellationToken: cancellationToken)).Where(m => byId.ContainsKey(m.CampaignId)).ToList();
        var (now, before) = (days.Where(m => m.Day >= from).ToLookup(m => m.CampaignId), days.Where(m => m.Day < from).ToLookup(m => m.CampaignId));

        var rows = campaigns.Where(c => now.Contains(c.Id)).Select(c => Row(c, Sum(c.Goal, now[c.Id]))).OrderByDescending(r => r.Spend).ToList();
        var goals = Enum.GetValues<SocialAdGoal>()
            .Select(goal =>
            {
                var mine = campaigns.Where(c => c.Goal == goal).ToList();
                var (current, earlier) = (Sum(goal, mine.SelectMany(c => now[c.Id])), Sum(goal, mine.SelectMany(c => before[c.Id])));
                var kind = SocialPaidRules.ResultOf(goal);
                return new SocialPaidGoalResponse(
                    goal, kind, mine.Count(c => now.Contains(c.Id)),
                    Kpi(current.Days == 0 ? null : current.Spend, earlier.Days == 0 ? null : earlier.Spend),
                    Kpi(current.Results, earlier.Results),
                    Kpi(SocialPaidRules.CostPerResult(kind, current.Spend, current.Results), SocialPaidRules.CostPerResult(kind, earlier.Spend, earlier.Results)));
            })
            .Where(g => g.Campaigns > 0 || g.Spend.Previous is not null)
            .ToList();

        var today = clock.CompanyToday;
        var settings = await social.GetSettingsAsync(cancellationToken: cancellationToken);
        var spentThisMonth = (await ads.SpendAsync(new DateOnly(today.Year, today.Month, 1), today, cancellationToken)).Sum(s => s.Amount);
        var (all, allBefore) = (days.Where(m => m.Day >= from).ToList(), days.Where(m => m.Day < from).ToList());
        return new SocialPaidResponse(
            from, to, previousFrom, previousTo, meta.Value.Enabled && options.Value.Enabled, await ads.LastReadAtAsync(cancellationToken),
            campaigns.Select(c => c.Currency).FirstOrDefault(c => !string.IsNullOrEmpty(c)),
            Kpi(all.Count == 0 ? null : all.Sum(m => m.Spend), allBefore.Count == 0 ? null : allBefore.Sum(m => m.Spend)),
            Kpi(SocialInsightRules.Sum(all.Select(m => m.Impressions)), SocialInsightRules.Sum(allBefore.Select(m => m.Impressions))),
            Kpi(SocialInsightRules.Sum(all.Select(m => m.Clicks)), SocialInsightRules.Sum(allBefore.Select(m => m.Clicks))),
            settings?.AdCapPerMonth, spentThisMonth, goals, rows,
            Splits((await ads.BreakdownsAsync(from, to, cancellationToken)).Where(b => byId.ContainsKey(b.CampaignId)).ToList()),
            await BoostedAsync(campaigns.Where(c => c.Target is not null && now.Contains(c.Id)).ToList(), now, cancellationToken));
    }

    private sealed record Totals(int Days, decimal Spend, long? Impressions, long? Clicks, long? Results);

    private static Totals Sum(SocialAdGoal goal, IEnumerable<SocialAdMetric> days)
    {
        var list = days.ToList();
        var impressions = SocialInsightRules.Sum(list.Select(m => m.Impressions));
        return new Totals(
            list.Count, list.Sum(m => m.Spend), impressions, SocialInsightRules.Sum(list.Select(m => m.Clicks)),
            SocialPaidRules.Results(goal, impressions, SocialInsightRules.Sum(list.Select(m => m.Messages)), SocialInsightRules.Sum(list.Select(m => m.Leads))));
    }

    private static SocialPaidCampaignResponse Row(SocialAdCampaign c, Totals t)
    {
        var kind = SocialPaidRules.ResultOf(c.Goal);
        return new SocialPaidCampaignResponse(
            c.Id, c.Name, c.Goal, c.Status, c.FromHourline, t.Spend, t.Impressions, t.Clicks, kind, t.Results,
            SocialPaidRules.CostPerResult(kind, t.Spend, t.Results));
    }

    private static List<SocialPaidSplitResponse> Splits(IReadOnlyList<SocialAdBreakdown> parts)
        => parts.GroupBy(b => b.Dimension).OrderBy(g => g.Key)
            .Select(g =>
            {
                var spend = g.Sum(b => b.Spend);
                return new SocialPaidSplitResponse(
                    g.Key,
                    g.GroupBy(b => b.Key, StringComparer.OrdinalIgnoreCase)
                        .Select(k => new SocialPaidPartResponse(
                            k.Key, k.Sum(b => b.Spend), spend > 0 ? Math.Round(100m * k.Sum(b => b.Spend) / spend, 1, MidpointRounding.AwayFromZero) : null,
                            SocialInsightRules.Sum(k.Select(b => b.Impressions)), SocialInsightRules.Sum(k.Select(b => b.Clicks)),
                            SocialInsightRules.Sum(k.Select(b => b.Results))))
                        .OrderByDescending(p => p.Spend).ThenBy(p => p.Key, StringComparer.Ordinal)
                        .Take(SocialPaidRules.TopParts)
                        .ToList());
            })
            .ToList();

    /// <summary>Each boosted post beside its ad: the post's own figures before the boost began and now, and what the ad did in the span.</summary>
    private async Task<List<SocialBoostedPostResponse>> BoostedAsync(
        IReadOnlyList<SocialAdCampaign> boosts, ILookup<long, SocialAdMetric> days, CancellationToken cancellationToken)
    {
        var readings = await analytics.PostMetricsAsync(boosts.Select(c => c.TargetId!.Value).Distinct().ToList(), cancellationToken);
        return boosts
            .Select(c =>
            {
                var target = c.Target!;
                var start = c.StartsAt is { } at ? clock.ToCompanyDate(at) : (DateOnly?)null;
                var mine = readings[target.Id].ToList();
                var beforeBoost = start is { } day ? mine.LastOrDefault(m => m.Day < day) : null;
                var latest = mine.LastOrDefault();
                var totals = Sum(c.Goal, days[c.Id]);
                var kind = SocialPaidRules.ResultOf(c.Goal);
                return new SocialBoostedPostResponse(
                    c.Id, c.Name, c.Goal, c.Status, target.PostId, target.Id, target.Account.Platform, target.Placement, start,
                    beforeBoost?.Reach, Interactions(beforeBoost), latest?.Reach, Interactions(latest),
                    totals.Spend, totals.Impressions, kind, totals.Results, SocialPaidRules.CostPerResult(kind, totals.Spend, totals.Results));
            })
            .OrderByDescending(b => b.Spend)
            .ToList();
    }

    private static long? Interactions(SocialPostMetric? m)
        => m is null ? null : SocialAnalyticsRules.Interactions(m.Likes, m.Comments, m.Shares, m.Saves);

    private static SocialKpiResponse Kpi(decimal? value, decimal? previous)
        => new(value, previous, value - previous, SocialInsightRules.ChangePercent(value, previous));
}
