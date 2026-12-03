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

            foreach (var target in await analytics.TargetsToReadAsync(now.AddDays(-options.Value.ReadDays), cancellationToken))
            {
                MetaPostFigures figures;
                try
                {
                    figures = target.Platform == SocialPlatform.Facebook
                        ? await meta.GetPagePostFiguresAsync(pageToken ??= await meta.GetPageTokenAsync(cancellationToken), target.ExternalId, cancellationToken)
                        : await meta.GetInstagramMediaFiguresAsync(target.ExternalId, target.Placement == SocialPlacement.Story, cancellationToken);
                }
                catch (MetaRefusedException refused)
                {
                    // removed on the platform, or a story past the day its figures last: nothing to read any more
                    logger.LogInformation("Meta gave no figures for target {TargetId}: {Message}", target.Id, refused.Message);
                    continue;
                }

                var reading = await analytics.GetPostMetricAsync(target.Id, today, cancellationToken);
                if (reading is null)
                {
                    reading = new SocialPostMetric { TargetId = target.Id, Day = today };
                    analytics.Add(reading);
                }

                (reading.Reach, reading.Views, reading.Likes, reading.Comments, reading.Shares, reading.Saves, reading.FetchedAt)
                    = (figures.Reach, figures.Views, figures.Likes, figures.Comments, figures.Shares, figures.Saves, now);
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
}
