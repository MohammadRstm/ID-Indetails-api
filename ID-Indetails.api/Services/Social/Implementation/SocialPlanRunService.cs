using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Proton.Actions;
using ID_Indetails.api.Proton.Usage;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.Auth.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// "Plan with Proton" runs on the Calendar (docs/social-media.md, "Planning with Proton"). Starting one checks what a
/// question to Proton checks, for every campaign at once, and queues it; the worker (<see cref="SocialPlanRunner"/>)
/// plans it. Only the money is held back from people who don't see Proton's budget.
/// </summary>
public sealed class SocialPlanRunService(
    ISocialPlanRunRepository runs,
    ISocialCampaignRepository campaigns,
    ISocialPostRepository posts,
    ProtonUsageService usage,
    IPermissionService permissions,
    ICurrentUser currentUser,
    SocialNotifier notifier,
    SocialPlanSignal signal,
    SocialPlanRunControl control,
    IUnitOfWork unitOfWork,
    IClock clock,
    IOptions<ProtonOptions> options) : ISocialPlanRunService
{
    private const string NotFound = "That plan isn't there.";

    public async Task<SocialPlanEstimateResponse> EstimateAsync(SocialPlanEstimateQuery query, CancellationToken cancellationToken = default)
    {
        var count = query.CampaignIds.Length;
        var mine = await usage.MineAsync(currentUser.Id, cancellationToken);
        decimal? usd = null;
        var basedOn = 0;
        if (await SeesMoneyAsync(cancellationToken))
        {
            var settings = options.Value.SocialPlanning;
            var estimate = SocialPlanRules.EstimateOf(
                await runs.RecentCampaignCostsAsync(settings.EstimateFromLast, cancellationToken), count, settings.FallbackRunsNeeded, settings.FallbackUsdPerCampaign);
            (usd, basedOn) = (estimate.Usd, estimate.BasedOnRuns);
        }

        return new SocialPlanEstimateResponse(count, count, mine.QuestionsRemaining, usd, basedOn);
    }

    public async Task<SocialPlanRunResponse> StartAsync(StartSocialPlanRunRequest request, CancellationToken cancellationToken = default)
    {
        var userId = currentUser.Id;
        var found = await campaigns.NamesAsync(request.CampaignIds, cancellationToken);
        if (found.Count != request.CampaignIds.Count)
        {
            throw new RequestValidationException(ErrorCodes.ValidationFailed, "campaignIds", "A campaign you chose isn't there any more. Choose again.");
        }

        if (!options.Value.Actions.IsOn(ProtonFamily.Social))
        {
            throw new BusinessRuleException(ErrorCodes.ProtonActionsOff, "Proton can't schedule social media posts now: it is switched off.");
        }

        // what a question checks (Proton on, the budget, the allowance), then room for one question per campaign
        var mine = await usage.EnsureCanAskAsync(userId, cancellationToken);
        if (mine.QuestionsRemaining < request.CampaignIds.Count)
        {
            throw new BusinessRuleException(
                ErrorCodes.ProtonAllowanceUsed,
                $"Each campaign takes one of your Proton questions, and you have {mine.QuestionsRemaining} left this month. Choose fewer campaigns.");
        }

        long id;
        await control.Starting.WaitAsync(cancellationToken);
        try
        {
            if (await runs.AnyGoingOnAsync(cancellationToken))
            {
                throw new ConflictException(ErrorCodes.SocialPlanBusy, "Proton is already planning. Wait for it to finish, or stop it.");
            }

            var run = new SocialPlanRun
            {
                StartedById = userId,
                DateFrom = request.From,
                DateTo = request.To,
                Status = SocialPlanRunStatus.Queued,
                CreatedAt = clock.UtcNow,
                Campaigns = request.CampaignIds
                    .Select((campaignId, position) => new SocialPlanRunCampaign { CampaignId = campaignId, Position = position, Status = SocialPlanCampaignStatus.Queued })
                    .ToList(),
            };
            runs.Add(run);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            id = run.Id;
        }
        finally
        {
            control.Starting.Release();
        }

        signal.Wake();
        return await GetAsync(id, cancellationToken);
    }

    public async Task<SocialPlanRunResponse?> CurrentAsync(CancellationToken cancellationToken = default)
    {
        var run = await runs.LatestAsync(cancellationToken);
        return run is not null && SocialPlanRules.IsCurrent(run.Status, run.FinishedAt, clock.UtcNow)
            ? await ToResponseAsync(run, cancellationToken)
            : null;
    }

    public async Task<SocialPlanRunResponse> GetAsync(long id, CancellationToken cancellationToken = default)
        => await ToResponseAsync(await runs.GetAsync(id, cancellationToken) ?? throw new NotFoundException(NotFound), cancellationToken);

    public async Task<SocialPlanRunResponse> StopAsync(long id, CancellationToken cancellationToken = default)
    {
        _ = await runs.GetAsync(id, cancellationToken) ?? throw new NotFoundException(NotFound);
        var now = clock.UtcNow;
        if (await runs.StopQueuedAsync(id, now, cancellationToken))
        {
            // the worker never took it: it ends here
            await runs.EndCampaignsAsync(id, SocialPlanCampaignStatus.Queued, SocialPlanCampaignStatus.Skipped, "Stopped before it was planned.", now, cancellationToken);
            await notifier.PlanRunEndedAsync((await runs.GetAsync(id, cancellationToken))!, currentUser.Id, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        else if (await runs.StopRunningAsync(id, cancellationToken))
        {
            // the worker ends the campaign it is on and tells whoever started the run
            await runs.EndCampaignsAsync(id, SocialPlanCampaignStatus.Queued, SocialPlanCampaignStatus.Skipped, "Stopped before it was planned.", now, cancellationToken);
            control.Cancel(id);
        }

        return await GetAsync(id, cancellationToken);
    }

    private async Task<bool> SeesMoneyAsync(CancellationToken cancellationToken)
        => (await permissions.GetAccessAsync(currentUser.Id, cancellationToken)).Has(PermissionCodes.ProtonBudgetManage);

    private async Task<SocialPlanRunResponse> ToResponseAsync(SocialPlanRun run, CancellationToken cancellationToken)
    {
        var names = await runs.CampaignNamesAsync(run.Campaigns.Select(c => c.CampaignId).ToList(), cancellationToken);
        var people = await posts.NamesAsync([run.StartedById], cancellationToken);
        var seesMoney = await SeesMoneyAsync(cancellationToken);
        return new SocialPlanRunResponse(
            run.Id,
            run.Status,
            run.DateFrom,
            run.DateTo,
            new PersonRefResponse(run.StartedById, people.GetValueOrDefault(run.StartedById) ?? string.Empty),
            run.CreatedAt,
            run.StartedAt,
            run.FinishedAt,
            run.Campaigns.Sum(c => c.PostsScheduled),
            seesMoney ? Math.Round(run.CostUsd, 4) : null,
            run.Campaigns.OrderBy(c => c.Position)
                .Select(c => new SocialPlanRunCampaignResponse(
                    c.CampaignId, names.GetValueOrDefault(c.CampaignId) ?? string.Empty, c.Status, c.PostsScheduled, c.Error, c.Summary))
                .ToList());
    }
}
