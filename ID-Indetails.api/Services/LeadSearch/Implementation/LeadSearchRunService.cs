using ID_Indetails.api.Business.LeadSearch;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.LeadSearch;
using ID_Indetails.api.DTO.Response.LeadSearch;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.LeadSearch.Abstraction;
using ID_Indetails.api.Repositories.Research.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.LeadSearch.Abstraction;
using ID_Indetails.api.Services.Research.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.LeadSearch.Implementation;

/// <summary>
/// Searches (docs/lead-search.md, "Costs"). A search starts only if its estimate fits under its own cap and what is left
/// of the month's, and while nothing else runs; it then runs in the background (<c>LeadSearchJob</c>).
/// </summary>
public sealed class LeadSearchRunService(
    ILeadSearchRepository leads,
    IResearchRepository research,
    IResearchSpending spending,
    LeadSearchViews views,
    LeadSearchSignal signal,
    IUnitOfWork unitOfWork,
    IClock clock,
    IOptions<LeadSearchOptions> options,
    IOptions<ResearchOptions> researchOptions) : ILeadSearchRunService
{
    private const string NotFound = "Search not found.";

    public async Task<LeadSearchRunsResponse> ListAsync(LeadSearchRunsQuery query, CancellationToken cancellationToken = default)
    {
        var actor = await views.RequireAsync(run: false, cancellationToken);
        var (items, total) = await leads.ListRunsAsync(query.Page, query.PageSize, cancellationToken);
        return new LeadSearchRunsResponse(
            await views.RunsAsync(items, cancellationToken), total, query.Page, query.PageSize, await views.MonthAsync(cancellationToken),
            actor.Has(PermissionCodes.LeadSearchRun));
    }

    public async Task<LeadSearchRunDetailResponse> GetAsync(long id, CancellationToken cancellationToken = default)
    {
        await views.RequireAsync(run: false, cancellationToken);
        var run = await leads.GetRunAsync(id, cancellationToken: cancellationToken) ?? throw new NotFoundException(NotFound);
        var byProvider = await research.SpentOnSearchByProviderAsync(ResearchService.LeadSearch, id, cancellationToken);
        var response = (await views.RunsAsync([run], cancellationToken))[0];
        if (run.Status is ResearchSearchStatus.Queued or ResearchSearchStatus.Running)
        {
            response = response with { SpentUsd = LeadSearchViews.Usd(byProvider.Values.Sum()) };
        }

        return new LeadSearchRunDetailResponse(
            response,
            LeadSearchViews.Usd(byProvider.GetValueOrDefault(ResearchProvider.Anthropic)),
            LeadSearchViews.Usd(byProvider.GetValueOrDefault(ResearchProvider.Exa)));
    }

    public async Task<LeadSearchEstimateResponse> EstimateAsync(CancellationToken cancellationToken = default)
    {
        await views.RequireAsync(run: false, cancellationToken);
        var o = options.Value;
        var (estimate, spent) = await EstimateAndSpentAsync(cancellationToken);
        var month = await views.MonthAsync(cancellationToken);
        var blocker = !views.Configured(needsExa: true) ? ErrorCodes.ResearchNotConfigured
            : await leads.ActiveRunAsync(cancellationToken) is not null ? ErrorCodes.LeadSearchBusy
            : !LeadSearchCosts.Fits(estimate.TotalUsd, o.SearchCapUsd, o.MonthCapUsd, spent) ? ErrorCodes.LeadSearchOverCap
            : null;
        return new LeadSearchEstimateResponse(
            estimate.Objectives,
            estimate.ExaSearches,
            estimate.ApproachA,
            estimate.PagesToCheck,
            LeadSearchViews.Usd(estimate.ExaUsd),
            LeadSearchViews.Usd(estimate.TriageUsd),
            LeadSearchViews.Usd(estimate.ApproachAUsd),
            LeadSearchViews.Usd(estimate.CheckUsd),
            LeadSearchViews.Usd(estimate.TotalUsd),
            o.SearchCapUsd,
            month,
            LeadSearchViews.Usd(LeadSearchCosts.CapFor(o.SearchCapUsd, o.MonthCapUsd, spent)),
            blocker is null,
            blocker);
    }

    public async Task<LeadSearchRunResponse> StartAsync(CancellationToken cancellationToken = default)
    {
        var actor = await views.RequireAsync(run: true, cancellationToken);
        var o = options.Value;
        views.RequireConfigured(needsExa: true);
        await views.RequireIdleAsync(cancellationToken);
        var (estimate, spent) = await EstimateAndSpentAsync(cancellationToken);
        var cap = LeadSearchCosts.CapFor(o.SearchCapUsd, o.MonthCapUsd, spent);
        if (estimate.Objectives == 0)
        {
            throw new BusinessRuleException(ErrorCodes.ValidationFailed, "No objective is switched on, so there is nothing to search.");
        }

        if (!LeadSearchCosts.Fits(estimate.TotalUsd, o.SearchCapUsd, o.MonthCapUsd, spent))
        {
            throw new BusinessRuleException(ErrorCodes.LeadSearchOverCap,
                $"This search could cost about ${LeadSearchViews.Usd(estimate.TotalUsd):0.00}, more than the ${LeadSearchViews.Usd(cap):0.00} it may spend now.");
        }

        var run = new LeadSearchRun
        {
            Kind = LeadSearchRunKind.Search,
            StartedById = actor.UserId,
            Status = ResearchSearchStatus.Queued,
            EstimateUsd = estimate.TotalUsd,
            CapUsd = cap,
            Objectives = estimate.Objectives,
            QueuedAt = clock.UtcNow,
        };
        leads.AddRun(run);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        signal.Wake();
        return (await views.RunsAsync([run], cancellationToken))[0];
    }

    public async Task<LeadSearchRunResponse> CancelAsync(long id, CancellationToken cancellationToken = default)
    {
        await views.RequireAsync(run: true, cancellationToken);
        var run = await leads.GetRunAsync(id, forUpdate: true, cancellationToken) ?? throw new NotFoundException(NotFound);
        if (run.Status is not (ResearchSearchStatus.Queued or ResearchSearchStatus.Running))
        {
            throw new BusinessRuleException(ErrorCodes.LeadSearchEnded, "This search has already ended.");
        }

        // a running search stops at its next step; one that hasn't started never will
        run.CancelRequested = true;
        if (run.Status == ResearchSearchStatus.Queued)
        {
            run.Status = ResearchSearchStatus.Cancelled;
            run.FinishedAt = clock.UtcNow;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return (await views.RunsAsync([run], cancellationToken))[0];
    }

    private async Task<(LeadSearchEstimate Estimate, decimal SpentThisMonth)> EstimateAndSpentAsync(CancellationToken cancellationToken)
    {
        var o = options.Value;
        var objectives = await leads.ListObjectivesAsync(activeOnly: true, cancellationToken);
        var settings = await leads.GetSettingsAsync(cancellationToken: cancellationToken);
        var searches = objectives.Sum(x => LeadObjectiveRules.Queries(x.Queries).Count);
        var estimate = LeadSearchCosts.Estimate(
            objectives.Count,
            searches,
            objectives.Count(x => x.HighValue),
            settings.PagesToCheck,
            o.ExaNumResults,
            o.TriageBatchSize,
            new LeadSearchPrices(researchOptions.Value.Prices.ExaSearchUsd, o.Estimates.TriageBatchUsd, o.Estimates.ApproachAObjectiveUsd, o.Estimates.CheckUsd));
        return (estimate, await spending.SpentThisMonthAsync(ResearchService.LeadSearch, cancellationToken));
    }
}
