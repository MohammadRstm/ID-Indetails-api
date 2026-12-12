using ID_Indetails.api.Business.LeadSearch;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.LeadSearch.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.LeadSearch.Abstraction;
using ID_Indetails.api.Services.Notifications.Abstraction;
using ID_Indetails.api.Services.Research.Abstraction;

namespace ID_Indetails.api.Services.LeadSearch.Implementation;

/// <summary>
/// Takes Lead Search's queued runs one at a time and runs each to its end. A run that reaches a cap ends early as
/// completed, keeping what it found, with the cap as its reason; one stopped by a provider fails with the provider's
/// reason; a cancelled one ends cancelled. Whoever started it is then told, and what it spent is read from the ledger.
/// </summary>
public sealed class LeadSearchRunner(
    ILeadSearchRepository leads,
    LeadSearchPass pass,
    LeadDeeperLook deeperLook,
    LeadObjectiveDrafting drafting,
    IResearchSpending spending,
    INotificationSender notifications,
    IUnitOfWork unitOfWork,
    IClock clock,
    ILogger<LeadSearchRunner> logger) : ILeadSearchRunner
{
    public const string SubjectType = "lead_search_run";

    public async Task InterruptLeftoversAsync(CancellationToken cancellationToken = default)
    {
        foreach (var run in await leads.RunningRunsAsync(cancellationToken))
        {
            await FinishAsync(run, ResearchSearchStatus.Interrupted, null, cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> RunNextAsync(CancellationToken cancellationToken = default)
    {
        var run = await leads.NextQueuedRunAsync(cancellationToken);
        if (run is null) return false;
        run.Status = ResearchSearchStatus.Running;
        run.StartedAt = clock.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var status = ResearchSearchStatus.Completed;
        LeadSearchStopReason? reason = null;
        try
        {
            switch (run.Kind)
            {
                case LeadSearchRunKind.Search:
                    await pass.RunAsync(run, cancellationToken);
                    break;
                case LeadSearchRunKind.DeeperLook:
                    await deeperLook.RunAsync(run, cancellationToken);
                    break;
                default:
                    await drafting.RunAsync(run, cancellationToken);
                    break;
            }
        }
        catch (LeadRunCancelledException)
        {
            status = ResearchSearchStatus.Cancelled;
        }
        catch (LeadRunStoppedException stopped)
        {
            reason = stopped.Reason;
            status = stopped.Reason is LeadSearchStopReason.SearchCap or LeadSearchStopReason.MonthCap
                ? ResearchSearchStatus.Completed
                : ResearchSearchStatus.Failed;
        }
        catch (LeadRunNotAllowedException)
        {
            logger.LogInformation("Lead Search run {RunId} may no longer go ahead.", run.Id);
            unitOfWork.DiscardChanges();
            status = ResearchSearchStatus.Failed;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // what the failure left staged is dropped; what was saved before it stays
            logger.LogError(exception, "Lead Search run {RunId} failed.", run.Id);
            unitOfWork.DiscardChanges();
            status = ResearchSearchStatus.Failed;
        }

        var current = await leads.GetRunAsync(run.Id, forUpdate: true, cancellationToken) ?? run;
        await FinishAsync(current, status, reason, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task FinishAsync(LeadSearchRun run, ResearchSearchStatus status, LeadSearchStopReason? reason, CancellationToken cancellationToken)
    {
        run.Status = status;
        run.StopReason = reason;
        run.FinishedAt = clock.UtcNow;
        run.SpentUsd = await spending.SpentOnSearchAsync(ResearchService.LeadSearch, run.Id, cancellationToken);
        await notifications.SendAsync(
            new NotificationDraft(NotificationKinds.LeadSearchFinished, null, DomainCodes.Leads, null, SubjectType, run.Id, new
            {
                kind = LeadJson.Name(run.Kind),
                status = LeadJson.Name(status),
                stopReason = reason is { } r ? LeadJson.Name(r) : null,
                qualified = run.Qualified,
                drafted = run.Kind == LeadSearchRunKind.ObjectiveDraft ? run.Kept : (int?)null,
                leadId = run.LeadId,
            }),
            [run.StartedById],
            cancellationToken);
    }
}
