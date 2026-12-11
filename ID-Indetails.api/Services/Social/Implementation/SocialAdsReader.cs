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
using System.Text.Json;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// Reads the company's ad account and the Page's instant forms into Hourline (docs/social-media.md, "Ads"): every
/// campaign's status, its days of the last <c>Social:Ads:ReadDays</c> (a day read again replaces its row, as late charges
/// settle), and leads Hourline doesn't have yet. A boost still being made is left to its own steps. A Meta that can't be
/// reached stops the run, and what was read until then is kept.
/// </summary>
public sealed class SocialAdsReader(
    IMetaClient meta,
    ISocialAdsRepository ads,
    ISocialRepository social,
    SocialNotifier notifier,
    IUnitOfWork unitOfWork,
    IClock clock,
    IOptions<MetaOptions> metaOptions,
    IOptions<SocialAdsOptions> options,
    ILogger<SocialAdsReader> logger) : ISocialAdsReader
{
    /// <summary>How far back the first reading of a form looks for leads.</summary>
    private const int FirstLeadDays = 90;

    private bool Connected => metaOptions.Value.Enabled && options.Value.Enabled;

    public async Task<int> ReadAdsAsync(CancellationToken cancellationToken = default)
    {
        if (!Connected)
        {
            return 0;
        }

        var now = clock.UtcNow;
        var today = clock.CompanyToday;
        var read = 0;
        try
        {
            var account = await meta.GetAdAccountAsync(options.Value.AccountPath, cancellationToken);
            var local = (await ads.ListCampaignsAsync(forUpdate: true, cancellationToken)).Where(c => c.ExternalId is not null).ToDictionary(c => c.ExternalId!);
            foreach (var found in await meta.ListAdCampaignsAsync(options.Value.AccountPath, cancellationToken))
            {
                if (!local.TryGetValue(found.Id, out var campaign))
                {
                    // a boost's campaign left behind by a lost answer: paused at Meta, never switched on, not shown
                    if (found.Name.Contains("(Hourline #", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    campaign = new SocialAdCampaign
                    {
                        ExternalId = found.Id,
                        Goal = SocialAdRules.GoalOf(found.Objective),
                        Step = SocialAdStep.Live,
                        CreatedAt = now,
                    };
                    ads.Add(campaign);
                }

                if (campaign.Step != SocialAdStep.Live)
                {
                    continue;
                }

                var was = campaign.Status;
                if (!campaign.FromHourline)
                {
                    campaign.Name = found.Name.Length <= SocialAdRules.MaxNameLength ? found.Name : found.Name[..SocialAdRules.MaxNameLength];
                    (campaign.DailyBudget, campaign.TotalBudget) = (found.DailyBudget, found.LifetimeBudget);
                    (campaign.StartsAt, campaign.EndsAt) = (found.StartTime, found.StopTime);
                }

                campaign.Currency = account.Currency;
                campaign.MetaStatus = found.EffectiveStatus;
                campaign.Status = SocialAdRules.StatusOf(found.EffectiveStatus, campaign.EndsAt, now);
                (campaign.ReadAt, campaign.UpdatedAt) = (now, now);
                if (campaign.Id == 0)
                {
                    // a campaign new to Hourline gets its id before its days point at it
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                }

                await ReadDaysAsync(campaign, today, now, cancellationToken);

                if (campaign.FromHourline && was != campaign.Status)
                {
                    if (campaign.Status == SocialAdStatus.Rejected)
                    {
                        await notifier.AdRejectedAsync(campaign, cancellationToken);
                    }
                    else if (campaign.Status == SocialAdStatus.Finished)
                    {
                        await notifier.AdFinishedAsync(campaign, cancellationToken);
                    }
                }

                read++;
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
            await CapAsync(today, account.Currency, cancellationToken);
        }
        catch (ServiceUnavailableException exception)
        {
            logger.LogWarning("Reading the ad account stopped after {Read} campaigns: {Code}.", read, exception.Code);
        }
        catch (MetaRefusedException refused)
        {
            logger.LogWarning("Meta refused reading the ad account ({Status}, code {Code}).", refused.Status, refused.Code);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return read;
    }

    public async Task<int> ReadLeadsAsync(CancellationToken cancellationToken = default)
    {
        if (!Connected)
        {
            return 0;
        }

        var now = clock.UtcNow;
        var arrived = new List<SocialLead>();
        try
        {
            var pageToken = await meta.GetPageTokenAsync(cancellationToken);
            var campaigns = (await ads.ListCampaignsAsync(cancellationToken: cancellationToken)).Where(c => c.ExternalId is not null).ToDictionary(c => c.ExternalId!);
            foreach (var form in await meta.ListLeadFormsAsync(pageToken, cancellationToken))
            {
                var since = await ads.LatestLeadAsync(form.Id, cancellationToken) ?? now.AddDays(-FirstLeadDays);
                var leads = await meta.ListLeadsAsync(pageToken, form.Id, since, cancellationToken);
                var known = await ads.KnownLeadsAsync(leads.Select(l => l.Id).ToList(), cancellationToken);
                foreach (var found in leads.Where(l => !known.Contains(l.Id)))
                {
                    var (fullName, phone, email, others) = SocialAdRules.SplitLead(found.Fields);
                    var answers = JsonSerializer.Serialize(others, SocialAdRules.Json);
                    var lead = new SocialLead
                    {
                        ExternalId = found.Id,
                        CampaignId = found.CampaignId is { } campaignId && campaigns.TryGetValue(campaignId, out var campaign) ? campaign.Id : null,
                        FormId = form.Id,
                        FormName = Cut(form.Name, 200),
                        FullName = Cut(fullName, 200),
                        Phone = Cut(phone, 50),
                        Email = Cut(email, 254),
                        Answers = answers.Length <= SocialAdRules.MaxAnswersLength ? answers : null,
                        SentAt = found.SentAt,
                        ReceivedAt = now,
                        Status = SocialLeadStatus.New,
                    };
                    ads.Add(lead);
                    arrived.Add(lead);
                }
            }
        }
        catch (ServiceUnavailableException exception)
        {
            logger.LogWarning("Reading the leads stopped after {Count}: {Code}.", arrived.Count, exception.Code);
        }
        catch (MetaRefusedException refused)
        {
            logger.LogWarning("Meta refused reading the leads ({Status}, code {Code}).", refused.Status, refused.Code);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (arrived.Count > 0)
        {
            var names = (await ads.ListCampaignsAsync(cancellationToken: cancellationToken)).ToDictionary(c => c.Id, c => c.Name);
            foreach (var group in arrived.GroupBy(l => l.CampaignId))
            {
                await notifier.LeadsReceivedAsync(group.Count(), group.Key, group.Key is { } id ? names.GetValueOrDefault(id) : null, cancellationToken);
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return arrived.Count;
    }

    private async Task ReadDaysAsync(SocialAdCampaign campaign, DateOnly today, DateTime now, CancellationToken cancellationToken)
    {
        // a campaign that ended long ago has nothing new to say
        if (campaign.EndsAt is { } end && clock.ToCompanyDate(end) < today.AddDays(-options.Value.ReadDays))
        {
            return;
        }

        foreach (var day in await meta.GetAdCampaignDaysAsync(campaign.ExternalId!, today.AddDays(-options.Value.ReadDays), today, cancellationToken))
        {
            var row = await ads.GetMetricAsync(campaign.Id, day.Day, cancellationToken);
            if (row is null)
            {
                row = new SocialAdMetric { CampaignId = campaign.Id, Day = day.Day };
                ads.Add(row);
            }

            (row.Spend, row.Reach, row.Impressions, row.Clicks, row.Messages, row.Leads, row.FetchedAt)
                = (day.Spend, day.Reach, day.Impressions, day.Clicks, day.Messages, day.Leads, now);
        }

        await ReadPartsAsync(campaign, today.AddDays(-options.Value.ReadDays), today, cancellationToken);
    }

    /// <summary>
    /// Where and to whom the campaign's days went. A split Meta refuses (one that needs switching on for the ad account,
    /// say) is skipped and the others are still read: the days themselves are already kept.
    /// </summary>
    private async Task ReadPartsAsync(SocialAdCampaign campaign, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        foreach (var (dimension, breakdowns) in SocialPaidRules.Breakdowns)
        {
            try
            {
                var parts = await meta.GetAdCampaignPartsAsync(campaign.ExternalId!, breakdowns, from, to, cancellationToken);
                var rows = parts
                    .GroupBy(p => (p.Day, Key: SocialPaidRules.Key(p.Key).ToLowerInvariant()))
                    .Where(g => g.Key.Key.Length > 0)
                    .Select(g => new SocialAdBreakdown
                    {
                        CampaignId = campaign.Id,
                        Day = g.Key.Day,
                        Dimension = dimension,
                        Key = g.Key.Key,
                        Spend = g.Sum(p => p.Spend),
                        Reach = SocialInsightRules.Sum(g.Select(p => p.Reach)),
                        Impressions = SocialInsightRules.Sum(g.Select(p => p.Impressions)),
                        Clicks = SocialInsightRules.Sum(g.Select(p => p.Clicks)),
                        Results = SocialInsightRules.Sum(g.Select(p => SocialPaidRules.Results(campaign.Goal, p.Messages, p.Leads))),
                    })
                    .ToList();
                await ads.ReplaceBreakdownsAsync(campaign.Id, dimension, from, rows, cancellationToken);
            }
            catch (MetaRefusedException refused)
            {
                logger.LogWarning(
                    "Meta refused a campaign's days by {Dimension} ({Status}, code {Code}).", dimension, refused.Status, refused.Code);
            }
        }
    }

    /// <summary>Tells the super admins, once a month, when the month's real spend reached its cap.</summary>
    private async Task CapAsync(DateOnly today, string currency, CancellationToken cancellationToken)
    {
        if ((await social.GetSettingsAsync(cancellationToken: cancellationToken))?.AdCapPerMonth is not { } cap)
        {
            return;
        }

        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var spent = (await ads.SpendAsync(monthStart, today, cancellationToken)).Sum(s => s.Amount);
        if (spent >= cap)
        {
            await notifier.AdCapReachedAsync(monthStart, spent, cap, currency, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }

    private static string? Cut(string? value, int length) => value is null ? null : value.Length <= length ? value : value[..length];
}
