using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// Reads the platforms' figures into Hourline (docs/social-media.md, "Analytics"): each connected account's followers,
/// and each place of a post that went out in the last <c>Social:Analytics:ReadDays</c>. A day keeps one reading for each;
/// reading again the same day replaces it. One post the platform won't answer for is skipped; a platform that can't be
/// reached stops the run, and what was read until then is kept.
/// </summary>
public sealed class SocialInsightsReader(
    IMetaClient meta,
    ISocialRepository social,
    ISocialAnalyticsRepository analytics,
    IUnitOfWork unitOfWork,
    IClock clock,
    IOptions<MetaOptions> metaOptions,
    IOptions<SocialAnalyticsOptions> options,
    ILogger<SocialInsightsReader> logger) : ISocialInsightsReader
{
    private const string InstagramDay = "period=day&metric_type=total_value";
    private const string InstagramMonth = "period=lifetime&metric_type=total_value&timeframe=this_month";

    public async Task<int> ReadAsync(CancellationToken cancellationToken = default)
    {
        if (!metaOptions.Value.Enabled)
        {
            return 0;
        }

        var now = clock.UtcNow;
        var today = clock.CompanyToday;
        var read = 0;
        string? pageToken = null;
        try
        {
            foreach (var account in (await social.ListAccountsAsync(cancellationToken: cancellationToken)).Where(a => a.Status == SocialAccountStatus.Ok))
            {
                var figures = account.Platform == SocialPlatform.Facebook
                    ? await meta.GetPageFiguresAsync(pageToken ??= await meta.GetPageTokenAsync(cancellationToken), cancellationToken)
                    : await meta.GetInstagramAccountFiguresAsync(account.ExternalId, cancellationToken);
                var reading = await analytics.GetAccountMetricAsync(account.Id, today, cancellationToken);
                if (reading is null)
                {
                    reading = new SocialAccountMetric { AccountId = account.Id, Day = today };
                    analytics.Add(reading);
                }

                (reading.Followers, reading.Reach, reading.Views, reading.FetchedAt) = (figures.Followers, figures.Reach, figures.Views, now);
                (reading.Interactions, reading.AccountsEngaged, reading.FollowsGained, reading.Unfollows)
                    = (figures.Interactions, figures.AccountsEngaged, figures.FollowsGained, figures.Unfollows);
                (reading.ProfileLinkTaps, reading.PageViews, reading.VideoViews, reading.Reach7d, reading.Reach28d)
                    = (figures.ProfileLinkTaps, figures.PageViews, figures.VideoViews, figures.Reach7d, figures.Reach28d);
                if (account.Platform == SocialPlatform.Instagram)
                {
                    await ReadBreakdownsAsync(account, today, cancellationToken);
                }

                if (SocialAnalyticsRules.AudienceDue(await analytics.LatestAudienceDayAsync(account.Id, cancellationToken), today))
                {
                    await ReadAudienceAsync(account, today, account.Platform == SocialPlatform.Facebook ? pageToken : null, cancellationToken);
                }

                read++;
            }

            await AddMissingItemsAsync(now, cancellationToken);
            foreach (var item in await analytics.ItemsToReadAsync(now.AddDays(-options.Value.ReadDays), cancellationToken))
            {
                MetaPostFigures figures;
                try
                {
                    figures = item.Platform == SocialPlatform.Facebook
                        ? await meta.GetPagePostFiguresAsync(pageToken ??= await meta.GetPageTokenAsync(cancellationToken), item.ExternalId, item.Format, cancellationToken)
                        : await meta.GetInstagramMediaFiguresAsync(item.ExternalId, item.Format, cancellationToken);
                }
                catch (MetaRefusedException refused)
                {
                    // removed on the platform, or a story past the day its figures last: nothing to read any more
                    logger.LogInformation("Meta gave no figures for item {ItemId}: {Message}", item.Id, refused.Message);
                    continue;
                }

                var reading = await analytics.GetPostMetricAsync(item.Id, today, cancellationToken);
                if (reading is null)
                {
                    reading = new SocialPostMetric { ItemId = item.Id, Day = today };
                    analytics.Add(reading);
                }

                (reading.Reach, reading.Views, reading.Likes, reading.Comments, reading.Shares, reading.Saves, reading.FetchedAt)
                    = (figures.Reach, figures.Views, figures.Likes, figures.Comments, figures.Shares, figures.Saves, now);
                (reading.Reposts, reading.ProfileVisits, reading.Follows, reading.LinkClicks, reading.Clicks, reading.Replies)
                    = (figures.Reposts, figures.ProfileVisits, figures.Follows, figures.LinkClicks, figures.Clicks, figures.Replies);
                (reading.NavForward, reading.NavBack, reading.NavExit, reading.NavNext)
                    = (figures.NavForward, figures.NavBack, figures.NavExit, figures.NavNext);
                (reading.WatchMsAvg, reading.WatchMsTotal, reading.SkipRate, reading.Plays)
                    = (figures.WatchMsAvg, figures.WatchMsTotal, figures.SkipRate, figures.Plays);
                reading.AgeDays = SocialAnalyticsRules.AgeDays(clock.ToCompanyDate(item.PublishedAt), today);
                reading.Settled = SocialAnalyticsRules.IsSettled(reading.AgeDays.Value);
                read++;
            }
        }
        catch (ServiceUnavailableException exception)
        {
            logger.LogWarning("Reading the social media figures stopped after {Read}: {Code}.", read, exception.Code);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return read;
    }

    /// <summary>How Instagram splits the account's day: by kind of content, and by followers or not. A split it doesn't give is left out.</summary>
    private async Task ReadBreakdownsAsync(SocialAccount account, DateOnly today, CancellationToken cancellationToken)
    {
        var rows = new List<SocialAccountBreakdown>();
        foreach (var (metric, dimension, metaMetric, metaBreakdown) in SocialAnalyticsRules.InstagramBreakdowns)
        {
            var parts = await meta.GetInstagramPartsAsync(account.ExternalId, metaMetric, metaBreakdown, InstagramDay, cancellationToken);
            rows.AddRange(SocialAnalyticsRules.Parts(parts).Select(part => new SocialAccountBreakdown
            {
                AccountId = account.Id, Day = today, Metric = metric, Dimension = dimension, Key = part.Key, Value = part.Value,
            }));
        }

        await analytics.ReplaceBreakdownsAsync(account.Id, today, rows, cancellationToken);
    }

    /// <summary>
    /// Who the account's audience is, kept as a snapshot of today: the platforms describe the month so far and keep no
    /// history. Nothing is kept when they give nothing, so the next reading asks again.
    /// </summary>
    private async Task ReadAudienceAsync(SocialAccount account, DateOnly today, string? pageToken, CancellationToken cancellationToken)
    {
        if (pageToken is not null)
        {
            foreach (var (dimension, metric) in SocialAnalyticsRules.PageAudiences)
            {
                Keep(SocialAudience.Followers, dimension, await meta.GetPagePartsAsync(pageToken, metric, cancellationToken));
            }

            return;
        }

        foreach (var (audience, metric) in SocialAnalyticsRules.InstagramAudiences)
        {
            foreach (var (dimension, breakdown) in SocialAnalyticsRules.AudienceSplits)
            {
                Keep(audience, dimension, await meta.GetInstagramPartsAsync(account.ExternalId, metric, breakdown, InstagramMonth, cancellationToken));
            }
        }

        void Keep(SocialAudience audience, SocialAudienceDimension dimension, IReadOnlyList<MetaPart> parts)
        {
            foreach (var part in SocialAnalyticsRules.Parts(parts))
            {
                analytics.Add(new SocialAudienceSnapshot
                {
                    AccountId = account.Id, Day = today, Audience = audience, Dimension = dimension, Key = part.Key, Value = part.Value,
                });
            }
        }
    }

    /// <summary>Every place that is out becomes an item, the thing its figures hang from.</summary>
    private async Task AddMissingItemsAsync(DateTime now, CancellationToken cancellationToken)
    {
        var missing = await analytics.TargetsWithoutItemAsync(cancellationToken);
        if (missing.Count == 0)
        {
            return;
        }

        foreach (var target in missing)
        {
            analytics.Add(new SocialPublishedItem
            {
                AccountId = target.AccountId,
                ExternalId = target.ExternalId,
                TargetId = target.Id,
                Format = SocialAnalyticsRules.FormatOf(target.Placement, target.MediaCount, target.Video),
                PublishedAt = target.PublishedAt,
                Permalink = target.Permalink,
                CreatedAt = now,
            });
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
