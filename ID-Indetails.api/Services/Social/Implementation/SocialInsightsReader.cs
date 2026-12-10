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
                read++;
            }

            await AddMissingItemsAsync(now, cancellationToken);
            foreach (var item in await analytics.ItemsToReadAsync(now.AddDays(-options.Value.ReadDays), cancellationToken))
            {
                MetaPostFigures figures;
                try
                {
                    figures = item.Platform == SocialPlatform.Facebook
                        ? await meta.GetPagePostFiguresAsync(pageToken ??= await meta.GetPageTokenAsync(cancellationToken), item.ExternalId, cancellationToken)
                        : await meta.GetInstagramMediaFiguresAsync(item.ExternalId, item.Format == SocialItemFormat.Story, cancellationToken);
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
