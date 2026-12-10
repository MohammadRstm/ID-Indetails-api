using System.Text.Json;
using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// The company's Meta ads (docs/social-media.md, "Ads"): what they spent and brought, from the figures read into
/// Hourline, and boosts made from a published post. A boost's campaign, ad set and ad are each made paused and saved
/// before the next; only the last step switches them on, so a step tried again never spends twice. A campaign whose
/// first step lost its answer is found again at Meta by the tag in its name before anything new is made.
/// </summary>
public sealed class SocialAdsService(
    ISocialAdsRepository ads,
    ISocialRepository social,
    ISocialAdsReader reader,
    IMetaClient meta,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork,
    IMemoryCache cache,
    IClock clock,
    IOptions<MetaOptions> metaOptions,
    IOptions<SocialAdsOptions> options) : ISocialAdsService
{
    public const string NotFound = "That ad campaign doesn't exist.";

    private const string RefreshedKey = "social:ads:refreshed";
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromMinutes(5);

    private bool Connected => metaOptions.Value.Enabled && options.Value.Enabled;

    public async Task<SocialAdsResponse> GetAsync(SocialAdsQuery query, CancellationToken cancellationToken = default)
    {
        var (from, to) = SocialAnalyticsRules.Range(query.From, query.To, clock.CompanyToday);
        var campaigns = await ads.ListCampaignsAsync(cancellationToken: cancellationToken);
        var days = (await ads.MetricsAsync(from, to, cancellationToken: cancellationToken)).ToLookup(m => m.CampaignId);

        var shown = campaigns
            .Where(c => query.Goal is null || c.Goal == query.Goal)
            .Where(c => query.Status is null || c.Status == query.Status)
            .Where(c => string.IsNullOrWhiteSpace(query.Search) || c.Name.Contains(query.Search.Trim(), StringComparison.OrdinalIgnoreCase))
            .Where(c => query.PostId is null || c.Target?.PostId == query.PostId)
            .ToList();
        var rows = shown.Select(c => Row(c, days[c.Id].ToList())).ToList();
        var currency = campaigns.Select(c => c.Currency).FirstOrDefault();
        var spend = rows.Sum(r => r.Spend);
        var messages = rows.Sum(r => r.Messages);
        var leads = rows.Sum(r => r.Leads);

        return new SocialAdsResponse(
            from,
            to,
            Connected,
            await ads.LastReadAtAsync(cancellationToken),
            new SocialAdTotalsResponse(
                currency, spend, rows.Sum(r => r.Reach), rows.Sum(r => r.Impressions), rows.Sum(r => r.Clicks), messages, leads,
                SocialAdRules.CostPer(spend, messages), SocialAdRules.CostPer(spend, leads)),
            rows,
            await CapsAsync(campaigns, cancellationToken));
    }

    public async Task<SocialAdResponse> GetCampaignAsync(long id, CancellationToken cancellationToken = default)
        => await ResponseAsync(await ads.GetCampaignAsync(id, cancellationToken: cancellationToken) ?? throw new NotFoundException(NotFound), cancellationToken);

    public async Task<SocialAdsRefreshResponse> RefreshAsync(CancellationToken cancellationToken = default)
    {
        RequireConnected();
        if (cache.TryGetValue(RefreshedKey, out _))
        {
            throw new BusinessRuleException(ErrorCodes.SocialFiguresJustRead, "The ads were read a few minutes ago. Try again shortly.");
        }

        cache.Set(RefreshedKey, true, RefreshEvery);
        var read = await reader.ReadAdsAsync(cancellationToken);
        return new SocialAdsRefreshResponse(read, await ads.LastReadAtAsync(cancellationToken));
    }

    public async Task<SocialAdResponse> BoostAsync(BoostSocialPostRequest request, CancellationToken cancellationToken = default)
    {
        RequireConnected();
        var target = await ads.GetTargetAsync(request.TargetId, cancellationToken)
            ?? throw new NotFoundException(SocialPostChanges.NotFound);
        var settings = await social.GetSettingsAsync(cancellationToken: cancellationToken);
        var campaigns = await ads.ListCampaignsAsync(cancellationToken: cancellationToken);

        SocialAdRules.CheckBoost(new SocialAdRules.BoostCheck(
            target is { Status: SocialTargetStatus.Published, ExternalId: not null },
            target.Account.Platform,
            target.Placement,
            request.Goal,
            request.DailyBudget,
            request.TotalBudget,
            request.Days,
            request.Audience,
            request.Housing,
            request.Chat,
            request.LeadFormId,
            options.Value.MinDailyBudget,
            settings?.AdCapPerBoost,
            settings?.AdCapPerMonth,
            PlannedThisMonth(campaigns))).ThrowIfDenied();

        var account = await meta.GetAdAccountAsync(options.Value.AccountPath, cancellationToken);
        if (!account.Active)
        {
            throw new BusinessRuleException(
                ErrorCodes.SocialAdNotBoostable, "The ad account can't run ads right now: check its payment method and status in Meta's Ads Manager.");
        }

        var leadForm = request.LeadFormId is { } formId
            ? (await meta.ListLeadFormsAsync(await meta.GetPageTokenAsync(cancellationToken), cancellationToken)).FirstOrDefault(f => f.Id == formId)
                ?? throw new RequestValidationException(ErrorCodes.ValidationFailed, "leadFormId", "That form isn't one of the Page's.")
            : null;

        var now = clock.UtcNow;
        var campaign = new SocialAdCampaign
        {
            Name = Name(request.Name, target.Post.Caption, request.Goal),
            Goal = request.Goal,
            Status = SocialAdStatus.SettingUp,
            Step = SocialAdStep.None,
            Currency = account.Currency,
            DailyBudget = request.DailyBudget,
            TotalBudget = request.TotalBudget,
            StartsAt = now,
            EndsAt = now.AddDays(request.Days),
            Audience = JsonSerializer.Serialize(request.Audience, SocialAdRules.Json),
            Housing = request.Housing,
            TargetId = target.Id,
            Chat = request.Goal == SocialAdGoal.Messages ? request.Chat : null,
            LeadFormId = leadForm?.Id,
            LeadFormName = leadForm?.Name,
            FromHourline = true,
            CreatedById = currentUser.Id,
            CreatedAt = now,
            UpdatedAt = now,
        };
        ads.Add(campaign);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await RunStepsAsync(campaign.Id, cancellationToken);
        return await GetCampaignAsync(campaign.Id, cancellationToken);
    }

    public async Task<SocialAdResponse> RetryAsync(long id, CancellationToken cancellationToken = default)
    {
        RequireConnected();
        var campaign = await ads.GetCampaignAsync(id, cancellationToken: cancellationToken) ?? throw new NotFoundException(NotFound);
        if (!SocialAdRules.CanRetry(campaign.Status))
        {
            throw new BusinessRuleException(ErrorCodes.SocialAdLocked, "Only a boost that failed can be tried again.");
        }

        await RunStepsAsync(id, cancellationToken);
        return await GetCampaignAsync(id, cancellationToken);
    }

    public Task<SocialAdResponse> PauseAsync(long id, CancellationToken cancellationToken = default)
        => SetStatusAsync(id, SocialAdRules.CanPause, "PAUSED", SocialAdStatus.Paused, "Only a running ad can be paused.", cancellationToken);

    public Task<SocialAdResponse> ResumeAsync(long id, CancellationToken cancellationToken = default)
        => SetStatusAsync(id, SocialAdRules.CanResume, "ACTIVE", SocialAdStatus.Active, "Only a paused ad can be started again.", cancellationToken);

    public Task<SocialAdResponse> StopAsync(long id, CancellationToken cancellationToken = default)
        => SetStatusAsync(id, SocialAdRules.CanStop, "ARCHIVED", SocialAdStatus.Stopped, "This ad has already ended.", cancellationToken);

    public async Task<SocialAdCapsResponse> GetCapsAsync(CancellationToken cancellationToken = default)
        => await CapsAsync(await ads.ListCampaignsAsync(cancellationToken: cancellationToken), cancellationToken);

    public async Task<SocialAdCapsResponse> UpdateCapsAsync(UpdateSocialAdCapsRequest request, CancellationToken cancellationToken = default)
    {
        var settings = await social.GetSettingsAsync(forUpdate: true, cancellationToken);
        if (settings is null)
        {
            settings = new SocialSettings();
            social.AddSettings(settings);
        }

        settings.AdCapPerBoost = request.PerBoost;
        settings.AdCapPerMonth = request.PerMonth;
        settings.UpdatedAt = clock.UtcNow;
        settings.UpdatedById = currentUser.Id;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await GetCapsAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SocialAdTargetingOptionResponse>> TargetingAsync(SocialAdTargetingQuery query, CancellationToken cancellationToken = default)
    {
        RequireConnected();
        var found = await meta.SearchAdTargetingAsync(query.Kind == SocialAdTargetingKind.Interest ? "interest" : "place", query.Q.Trim(), cancellationToken);
        return found
            .Where(o => query.Kind == SocialAdTargetingKind.Interest || o.Kind is "country" or "city")
            .Select(o => new SocialAdTargetingOptionResponse(
                o.Key,
                o.Name,
                query.Kind == SocialAdTargetingKind.Interest ? null : o.Kind == "country" ? SocialAdPlaceKind.Country : SocialAdPlaceKind.City,
                o.CountryCode))
            .ToList();
    }

    public async Task<IReadOnlyList<SocialLeadFormResponse>> LeadFormsAsync(CancellationToken cancellationToken = default)
    {
        RequireConnected();
        var forms = await meta.ListLeadFormsAsync(await meta.GetPageTokenAsync(cancellationToken), cancellationToken);
        return forms.Select(f => new SocialLeadFormResponse(f.Id, f.Name, f.Active)).ToList();
    }

    /// <summary>
    /// Carries a boost on from the step it reached. Each step's id is saved before the next is asked for. A refusal or
    /// an unreachable Meta leaves it failed, with what Meta said; nothing it made spends, as all of it is paused.
    /// </summary>
    private async Task RunStepsAsync(long id, CancellationToken cancellationToken)
    {
        var campaign = await ads.GetCampaignAsync(id, forUpdate: true, cancellationToken) ?? throw new NotFoundException(NotFound);
        var target = campaign.Target ?? throw new NotFoundException(SocialPostChanges.NotFound);
        var audience = JsonSerializer.Deserialize<SocialAdAudience>(campaign.Audience!, SocialAdRules.Json)!;
        var account = options.Value.AccountPath;
        var tagged = $"{campaign.Name} {Tag(campaign.Id)}";
        try
        {
            if (campaign.Step == SocialAdStep.None)
            {
                // a first step whose answer was lost may have made the campaign: take it rather than make another
                var earlier = (await meta.ListAdCampaignsAsync(account, cancellationToken)).FirstOrDefault(c => c.Name.EndsWith(Tag(campaign.Id), StringComparison.Ordinal));
                campaign.ExternalId = earlier?.Id
                    ?? await meta.CreateAdCampaignAsync(account, new MetaCampaignRequest(tagged, SocialAdRules.Objective(campaign.Goal), campaign.Housing), cancellationToken);
                await SaveStepAsync(campaign, SocialAdStep.Campaign, cancellationToken);
            }

            if (campaign.Step == SocialAdStep.Campaign)
            {
                campaign.AdSetExternalId = await meta.CreateAdSetAsync(
                    account,
                    new MetaAdSetRequest(
                        campaign.ExternalId!, tagged, SocialAdRules.OptimizationGoal(campaign.Goal), SocialAdRules.DestinationType(campaign.Goal, campaign.Chat),
                        campaign.DailyBudget, campaign.TotalBudget, Later(campaign.StartsAt!.Value), campaign.EndsAt!.Value,
                        SocialAdRules.Targeting(audience, campaign.Housing), metaOptions.Value.PageId),
                    cancellationToken);
                await SaveStepAsync(campaign, SocialAdStep.AdSet, cancellationToken);
            }

            if (campaign.Step == SocialAdStep.AdSet)
            {
                var facebook = target.Account.Platform == SocialPlatform.Facebook;
                campaign.AdExternalId = await meta.CreateAdAsync(
                    account,
                    new MetaAdRequest(
                        campaign.AdSetExternalId!, tagged, metaOptions.Value.PageId,
                        facebook ? target.ExternalId : null, facebook ? null : target.ExternalId, campaign.LeadFormId),
                    cancellationToken);
                await SaveStepAsync(campaign, SocialAdStep.Ad, cancellationToken);
            }

            if (campaign.Step == SocialAdStep.Ad)
            {
                // the campaign last: until it is on, nothing below it spends
                await meta.SetAdStatusAsync(campaign.AdExternalId!, "ACTIVE", cancellationToken);
                await meta.SetAdStatusAsync(campaign.AdSetExternalId!, "ACTIVE", cancellationToken);
                await meta.SetAdStatusAsync(campaign.ExternalId!, "ACTIVE", cancellationToken);
                campaign.Status = SocialAdStatus.InReview;
                campaign.ErrorMessage = null;
                await SaveStepAsync(campaign, SocialAdStep.Live, cancellationToken);
            }
        }
        catch (MetaRefusedException refused)
        {
            await FailAsync(campaign, refused.UserMessage ?? refused.Message, cancellationToken);
        }
        catch (ServiceUnavailableException)
        {
            await FailAsync(campaign, SocialRules.UnavailableMessage, cancellationToken);
        }
    }

    private async Task SaveStepAsync(SocialAdCampaign campaign, SocialAdStep step, CancellationToken cancellationToken)
    {
        campaign.Step = step;
        campaign.UpdatedAt = clock.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task FailAsync(SocialAdCampaign campaign, string message, CancellationToken cancellationToken)
    {
        campaign.Status = SocialAdStatus.Failed;
        campaign.ErrorMessage = message.Length <= SocialAdRules.MaxErrorLength ? message : message[..SocialAdRules.MaxErrorLength];
        campaign.UpdatedAt = clock.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task<SocialAdResponse> SetStatusAsync(
        long id, Func<SocialAdStatus, bool> allowed, string metaStatus, SocialAdStatus status, string refusal, CancellationToken cancellationToken)
    {
        RequireConnected();
        var campaign = await ads.GetCampaignAsync(id, forUpdate: true, cancellationToken) ?? throw new NotFoundException(NotFound);
        if (!allowed(campaign.Status) || campaign is not { Step: SocialAdStep.Live, ExternalId: not null })
        {
            throw new BusinessRuleException(ErrorCodes.SocialAdLocked, refusal);
        }

        try
        {
            await meta.SetAdStatusAsync(campaign.ExternalId, metaStatus, cancellationToken);
        }
        catch (MetaRefusedException refused)
        {
            throw new BusinessRuleException(ErrorCodes.SocialAdLocked, refused.UserMessage ?? "Meta refused the change.");
        }

        campaign.Status = status;
        campaign.MetaStatus = metaStatus;
        campaign.UpdatedAt = clock.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await ResponseAsync(campaign, cancellationToken);
    }

    private async Task<SocialAdResponse> ResponseAsync(SocialAdCampaign campaign, CancellationToken cancellationToken)
    {
        var from = campaign.StartsAt is { } start ? clock.ToCompanyDate(start) : clock.CompanyToday.AddDays(-90);
        var days = await ads.MetricsAsync(from, clock.CompanyToday, campaign.Id, cancellationToken);
        return new SocialAdResponse(
            Row(campaign, days),
            campaign.Audience is null ? null : JsonSerializer.Deserialize<SocialAdAudience>(campaign.Audience, SocialAdRules.Json),
            campaign.Housing,
            campaign.Chat,
            campaign.LeadFormName,
            campaign.MetaStatus,
            days.Select(d => new SocialAdDayResponse(d.Day, d.Spend, d.Reach, d.Impressions, d.Clicks, d.Messages, d.Leads)).ToList(),
            campaign.ReadAt);
    }

    private static SocialAdRowResponse Row(SocialAdCampaign c, IReadOnlyCollection<SocialAdMetric> days)
    {
        var audience = c.Audience is null ? null : JsonSerializer.Deserialize<SocialAdAudience>(c.Audience, SocialAdRules.Json);
        return new SocialAdRowResponse(
            c.Id, c.Name, c.Goal, c.Status, c.FromHourline, c.Currency, c.DailyBudget, c.TotalBudget, c.StartsAt, c.EndsAt,
            c.Target?.PostId, c.Target?.Account.Platform, c.Target?.Placement, c.Target?.Permalink,
            audience?.Facebook ?? true, audience?.Instagram ?? true,
            days.Sum(d => d.Spend), days.Sum(d => d.Reach ?? 0), days.Sum(d => d.Impressions ?? 0), days.Sum(d => d.Clicks ?? 0),
            days.Sum(d => d.Messages ?? 0), days.Sum(d => d.Leads ?? 0),
            c.Step == SocialAdStep.Live && SocialAdRules.CanPause(c.Status),
            c.Step == SocialAdStep.Live && SocialAdRules.CanResume(c.Status),
            c.Step == SocialAdStep.Live && SocialAdRules.CanStop(c.Status),
            SocialAdRules.CanRetry(c.Status),
            c.ErrorMessage);
    }

    private async Task<SocialAdCapsResponse> CapsAsync(IReadOnlyList<SocialAdCampaign> campaigns, CancellationToken cancellationToken)
    {
        var settings = await social.GetSettingsAsync(cancellationToken: cancellationToken);
        var monthStart = new DateOnly(clock.CompanyToday.Year, clock.CompanyToday.Month, 1);
        var spent = (await ads.SpendAsync(monthStart, clock.CompanyToday, cancellationToken)).Sum(s => s.Amount);
        return new SocialAdCapsResponse(
            settings?.AdCapPerBoost, settings?.AdCapPerMonth, PlannedThisMonth(campaigns), spent,
            campaigns.Select(c => c.Currency).FirstOrDefault(), options.Value.MinDailyBudget, SocialAdRules.MaxDays);
    }

    /// <summary>What the boosts started this calendar month (company time) plan to spend, unless they failed or were refused.</summary>
    private decimal PlannedThisMonth(IEnumerable<SocialAdCampaign> campaigns)
    {
        var monthStart = clock.CompanyDayStartUtc(new DateOnly(clock.CompanyToday.Year, clock.CompanyToday.Month, 1));
        return campaigns
            .Where(c => c.FromHourline && c.CreatedAt >= monthStart && c.Status is not (SocialAdStatus.Failed or SocialAdStatus.Rejected))
            .Sum(c => SocialAdRules.Planned(c.DailyBudget, c.TotalBudget, Days(c)));
    }

    private static int Days(SocialAdCampaign c)
        => c is { StartsAt: { } start, EndsAt: { } end } ? Math.Max(1, (int)Math.Round((end - start).TotalDays)) : 1;

    /// <summary>A start Meta takes: never in the past by the time the ad set reaches it.</summary>
    private DateTime Later(DateTime start) => start > clock.UtcNow.AddMinutes(5) ? start : clock.UtcNow.AddMinutes(5);

    /// <summary>The tag a boost's name carries at Meta, by which a campaign made by a lost answer is found again.</summary>
    public static string Tag(long id) => $"(Hourline #{id})";

    private static string Name(string? given, string caption, SocialAdGoal goal)
    {
        if (!string.IsNullOrWhiteSpace(given))
        {
            return given.Trim();
        }

        var start = caption.Split('\n', 2)[0].Trim();
        start = start.Length > 60 ? start[..60].TrimEnd() + "…" : start;
        var label = goal switch { SocialAdGoal.Messages => "Messages", SocialAdGoal.Leads => "Leads", _ => "Seen" };
        return start.Length == 0 ? $"Boost · {label}" : $"{start} · {label}";
    }

    private void RequireConnected()
    {
        if (!Connected)
        {
            throw new ServiceUnavailableException(ErrorCodes.SocialAdsNotConfigured, SocialAdRules.NotConfiguredMessage);
        }
    }
}
