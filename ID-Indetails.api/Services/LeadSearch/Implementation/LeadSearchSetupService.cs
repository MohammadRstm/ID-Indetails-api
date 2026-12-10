using System.Text.Json;
using ID_Indetails.api.Business.LeadSearch;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.LeadSearch;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.LeadSearch;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.LeadSearch.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.LeadSearch.Abstraction;
using ID_Indetails.api.Services.Research.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.LeadSearch.Implementation;

/// <summary>
/// The profile and the objectives (docs/lead-search.md, "Setup"). Anyone who may see Lead Search reads them; changing
/// them needs <c>lead_search:run</c>. A market an active objective searches can't be taken off the profile. Claude may
/// draft objectives from the profile ("Drafting objectives"): a drafting run costs money, so it starts only under its
/// cap and what is left of the month's, while nothing else runs, and its drafts are added switched off.
/// </summary>
public sealed class LeadSearchSetupService(
    ILeadSearchRepository leads,
    LeadSearchViews views,
    IResearchSpending spending,
    LeadSearchSignal signal,
    IUnitOfWork unitOfWork,
    IClock clock,
    IOptions<LeadSearchOptions> options) : ILeadSearchSetupService
{
    private const string ObjectiveNotFound = "Objective not found.";

    public async Task<LeadSearchSettingsResponse> GetSettingsAsync(CancellationToken cancellationToken = default)
    {
        var actor = await views.RequireAsync(run: false, cancellationToken);
        var settings = await leads.GetSettingsAsync(cancellationToken: cancellationToken);
        return await SettingsAsync(settings, actor.Has(PermissionCodes.LeadSearchRun), cancellationToken);
    }

    public async Task<LeadSearchSettingsResponse> UpdateSettingsAsync(UpdateLeadSearchSettingsRequest request, CancellationToken cancellationToken = default)
    {
        var actor = await views.RequireAsync(run: true, cancellationToken);
        var markets = request.Markets
            .Select(m => new LeadMarket(
                m.Code.Trim().ToUpperInvariant(),
                m.Name.Trim(),
                m.Languages.Select(l => l.Trim().ToLowerInvariant()).Distinct().ToList()))
            .ToList();

        var codes = markets.Select(m => m.Code).ToHashSet();
        var stranded = (await leads.ListObjectivesAsync(activeOnly: true, cancellationToken))
            .Where(o => !codes.Contains(o.Market) || !markets.First(m => m.Code == o.Market).Languages.Contains(o.Language))
            .Select(o => o.Code)
            .ToList();
        if (stranded.Count > 0)
        {
            throw new BusinessRuleException(ErrorCodes.LeadSearchMarketInUse,
                $"Switch off or move these objectives first, as they search a market or language you took out: {string.Join(", ", stranded)}.");
        }

        var settings = await leads.GetSettingsAsync(forUpdate: true, cancellationToken);
        settings.Description = request.Description.Trim();
        settings.Services = ListJson(request.Services);
        settings.ProjectTypes = ListJson(request.ProjectTypes);
        settings.Markets = JsonSerializer.Serialize(markets, LeadSearchProfile.Json);
        settings.IdealClients = ListJson(request.IdealClients);
        settings.Exclusions = ListJson(request.Exclusions);
        settings.Signals = ListJson(request.Signals);
        settings.PagesToCheck = request.PagesToCheck;
        settings.UpdatedAt = clock.UtcNow;
        settings.UpdatedById = actor.UserId;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await SettingsAsync(settings, canEdit: true, cancellationToken);
    }

    public async Task<LeadObjectivesResponse> ListObjectivesAsync(CancellationToken cancellationToken = default)
    {
        var actor = await views.RequireAsync(run: false, cancellationToken);
        var objectives = await leads.ListObjectivesAsync(activeOnly: false, cancellationToken);
        var profile = LeadSearchProfile.From(await leads.GetSettingsAsync(cancellationToken: cancellationToken));
        var pairs = LeadObjectiveDraftRules.Pairs(profile, objectives)
            .Select(p => new LeadObjectivePairResponse(p.Market, profile.MarketName(p.Market), p.Language, p.Active, p.Gap))
            .ToList();
        return new LeadObjectivesResponse(objectives.Select(Objective).ToList(), pairs, actor.Has(PermissionCodes.LeadSearchRun));
    }

    public async Task<LeadObjectiveResponse> CreateObjectiveAsync(LeadObjectiveRequest request, CancellationToken cancellationToken = default)
    {
        await views.RequireAsync(run: true, cancellationToken);
        var objective = new LeadObjective { CreatedAt = clock.UtcNow };
        await ApplyAsync(objective, request, exceptId: null, cancellationToken);
        leads.AddObjective(objective);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Objective(objective);
    }

    public async Task<LeadObjectiveResponse> UpdateObjectiveAsync(long id, LeadObjectiveRequest request, CancellationToken cancellationToken = default)
    {
        await views.RequireAsync(run: true, cancellationToken);
        var objective = await leads.GetObjectiveAsync(id, forUpdate: true, cancellationToken) ?? throw new NotFoundException(ObjectiveNotFound);
        await ApplyAsync(objective, request, exceptId: id, cancellationToken);

        // a draft switched on is an ordinary objective from then on: it may run, so it is never discarded
        if (objective.Active) objective.DraftedByRunId = null;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Objective(objective);
    }

    public async Task DeleteObjectiveAsync(long id, CancellationToken cancellationToken = default)
    {
        await views.RequireAsync(run: true, cancellationToken);
        var objective = await leads.GetObjectiveAsync(id, forUpdate: true, cancellationToken) ?? throw new NotFoundException(ObjectiveNotFound);
        if (objective.DraftedByRunId is null)
        {
            throw new BusinessRuleException(ErrorCodes.LeadObjectiveNotDraft,
                "Only a draft that was never switched on can be discarded. Switch this objective off instead.");
        }

        leads.RemoveObjective(objective);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<LeadObjectiveDraftEstimateResponse> DraftEstimateAsync(CancellationToken cancellationToken = default)
    {
        await views.RequireAsync(run: false, cancellationToken);
        var o = options.Value;
        var spent = await spending.SpentThisMonthAsync(ResearchService.LeadSearch, cancellationToken);
        var blocker = !views.Configured(needsExa: false) ? ErrorCodes.ResearchNotConfigured
            : await leads.ActiveRunAsync(cancellationToken) is not null ? ErrorCodes.LeadSearchBusy
            : !LeadSearchCosts.Fits(o.Estimates.DraftTripUsd, o.DraftCapUsd, o.MonthCapUsd, spent) ? ErrorCodes.LeadSearchOverCap
            : null;
        return new LeadObjectiveDraftEstimateResponse(
            LeadSearchViews.Usd(o.Estimates.DraftUsd),
            LeadSearchViews.Usd(o.Estimates.DraftTripUsd),
            o.DraftCapUsd,
            LeadObjectiveDraftRules.MaxForPair,
            LeadObjectiveDraftRules.MaxForGaps,
            await views.MonthAsync(cancellationToken),
            blocker is null,
            blocker);
    }

    public async Task<LeadSearchRunResponse> DraftObjectivesAsync(DraftLeadObjectivesRequest request, CancellationToken cancellationToken = default)
    {
        var actor = await views.RequireAsync(run: true, cancellationToken);
        var o = options.Value;
        var market = string.IsNullOrWhiteSpace(request.Market) ? null : request.Market.Trim().ToUpperInvariant();
        var language = market is null ? null : request.Language?.Trim().ToLowerInvariant();
        if (market is not null)
        {
            var profile = LeadSearchProfile.From(await leads.GetSettingsAsync(cancellationToken: cancellationToken));
            if (!profile.Markets.Any(m => m.Code == market && m.Languages.Contains(language!)))
            {
                throw new BusinessRuleException(ErrorCodes.LeadObjectiveMarketUnknown,
                    "Choose one of the profile's markets, in a language searched there.");
            }
        }

        views.RequireConfigured(needsExa: false);
        await views.RequireIdleAsync(cancellationToken);
        var spent = await spending.SpentThisMonthAsync(ResearchService.LeadSearch, cancellationToken);
        var cap = LeadSearchCosts.CapFor(o.DraftCapUsd, o.MonthCapUsd, spent);
        if (!LeadSearchCosts.Fits(o.Estimates.DraftTripUsd, o.DraftCapUsd, o.MonthCapUsd, spent))
        {
            throw new BusinessRuleException(ErrorCodes.LeadSearchOverCap,
                $"Drafting could cost up to ${LeadSearchViews.Usd(o.Estimates.DraftTripUsd):0.00}, more than the ${LeadSearchViews.Usd(cap):0.00} left this month.");
        }

        var run = new LeadSearchRun
        {
            Kind = LeadSearchRunKind.ObjectiveDraft,
            Market = market,
            Language = language,
            StartedById = actor.UserId,
            Status = ResearchSearchStatus.Queued,
            EstimateUsd = o.Estimates.DraftUsd,
            CapUsd = cap,
            Objectives = market is null ? LeadObjectiveDraftRules.MaxForGaps : request.Count,
            QueuedAt = clock.UtcNow,
        };
        leads.AddRun(run);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        signal.Wake();
        return (await views.RunsAsync([run], cancellationToken))[0];
    }

    private async Task ApplyAsync(LeadObjective objective, LeadObjectiveRequest request, long? exceptId, CancellationToken cancellationToken)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        var market = request.Market.Trim().ToUpperInvariant();
        var language = request.Language.Trim().ToLowerInvariant();
        var profile = LeadSearchProfile.From(await leads.GetSettingsAsync(cancellationToken: cancellationToken));
        var profileMarket = profile.Markets.FirstOrDefault(m => m.Code == market);
        if (profileMarket is null || !profileMarket.Languages.Contains(language))
        {
            throw new BusinessRuleException(ErrorCodes.LeadObjectiveMarketUnknown,
                "Choose one of the profile's markets, in a language searched there.");
        }

        if (await leads.ObjectiveCodeTakenAsync(code, exceptId, cancellationToken))
        {
            throw new ConflictException(ErrorCodes.LeadObjectiveCodeTaken, "Another objective already has this code.");
        }

        objective.Code = code;
        objective.Market = market;
        objective.Language = language;
        objective.Dialect = request.Dialect;
        objective.City = string.IsNullOrWhiteSpace(request.City) ? null : request.City.Trim();
        objective.Category = request.Category.Trim();
        objective.Window = request.Window;
        objective.Intent = request.Intent;
        objective.Brief = request.Brief.Trim();
        objective.Queries = ListJson(request.Queries);
        objective.Active = request.Active;
        objective.HighValue = request.HighValue;
        objective.NeedsReview = request.NeedsReview;
        objective.UpdatedAt = clock.UtcNow;
    }

    private async Task<LeadSearchSettingsResponse> SettingsAsync(LeadSearchSettings settings, bool canEdit, CancellationToken cancellationToken)
    {
        var profile = LeadSearchProfile.From(settings);
        var names = settings.UpdatedById is { } by ? await leads.NamesAsync([by], cancellationToken) : new Dictionary<long, string>();
        return new LeadSearchSettingsResponse(
            profile.Description,
            profile.Services,
            profile.ProjectTypes,
            profile.Markets.Select(m => new LeadMarketResponse(m.Code, m.Name, m.Languages)).ToList(),
            profile.IdealClients,
            profile.Exclusions,
            profile.Signals,
            settings.PagesToCheck,
            settings.UpdatedAt,
            settings.UpdatedById is { } id && names.TryGetValue(id, out var name) ? new PersonRefResponse(id, name) : null,
            canEdit);
    }

    private static LeadObjectiveResponse Objective(LeadObjective o) => new(
        o.Id,
        o.Code,
        o.Market,
        o.Language,
        o.Dialect,
        o.City,
        o.Category,
        o.Window,
        o.Intent,
        o.Brief,
        LeadObjectiveRules.Queries(o.Queries),
        o.Active,
        o.HighValue,
        o.NeedsReview,
        o.DraftedByRunId is null ? null : o.CreatedAt,
        o.UpdatedAt);

    /// <summary>A list stored as JSON: trimmed, without blanks or repeats.</summary>
    private static string ListJson(IReadOnlyList<string> items)
        => JsonSerializer.Serialize(items.Select(i => i.Trim()).Where(i => i.Length > 0).Distinct().ToList(), LeadSearchProfile.Json);
}
