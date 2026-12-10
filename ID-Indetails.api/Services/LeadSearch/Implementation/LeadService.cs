using ID_Indetails.api.Business.Auth;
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
/// The leads (docs/lead-search.md, "Leads"). A lead's matching client is named only to someone who may see that client
/// (<c>client:view</c> in its domain); anyone else sees that it is an existing client, and no more.
/// </summary>
public sealed class LeadService(
    ILeadSearchRepository leads,
    IResearchSpending spending,
    LeadSearchViews views,
    LeadDeeperLook deeperLook,
    LeadSearchSignal signal,
    IUnitOfWork unitOfWork,
    IClock clock,
    IOptions<LeadSearchOptions> options) : ILeadService
{
    private const string NotFound = "Lead not found.";

    public async Task<LeadsResponse> ListAsync(LeadsQuery query, CancellationToken cancellationToken = default)
    {
        await views.RequireAsync(run: false, cancellationToken);
        var today = clock.CompanyToday;
        var (items, total) = await leads.ListLeadsAsync(new LeadFilter(
            query.Market?.Trim().ToUpperInvariant(), query.Language?.Trim().ToLowerInvariant(), query.Label, query.Status,
            query.DeadlineBefore, query.IncludeHidden, today, query.Page, query.PageSize), cancellationToken);
        return new LeadsResponse(items.Select(l => new LeadSummaryResponse(
            l.Id,
            l.Url,
            l.Organisation,
            l.PrivatePerson,
            l.Market,
            l.Language,
            l.Service,
            l.Stage,
            l.Intent,
            LeadCheckRules.LabelOn(l.Label, l.Deadline, today),
            l.Deadline,
            l.PublishedOn,
            l.DateSource,
            l.Score,
            l.Status,
            l.ClientId is null ? null : l.ClientMatch,
            l.CheckedAt)).ToList(), total, query.Page, query.PageSize);
    }

    public async Task<LeadResponse> GetAsync(long id, CancellationToken cancellationToken = default)
    {
        var actor = await views.RequireAsync(run: false, cancellationToken);
        var lead = await leads.GetLeadAsync(id, cancellationToken: cancellationToken) ?? throw new NotFoundException(NotFound);
        return await DescribeAsync(actor, lead, cancellationToken);
    }

    public async Task<LeadResponse> UpdateAsync(long id, UpdateLeadRequest request, CancellationToken cancellationToken = default)
    {
        var actor = await views.RequireAsync(run: true, cancellationToken);
        var lead = await leads.GetLeadAsync(id, forUpdate: true, cancellationToken) ?? throw new NotFoundException(NotFound);
        var now = clock.UtcNow;
        if (request.Status is { } status && status != lead.Status)
        {
            lead.Status = status;
            lead.DecidedById = actor.UserId;
            lead.DecidedAt = now;
        }

        if (request.Note is not null)
        {
            lead.Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        }

        lead.UpdatedAt = now;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await DescribeAsync(actor, lead, cancellationToken);
    }

    public async Task<LeadSearchRunResponse> StartDeeperLookAsync(long id, CancellationToken cancellationToken = default)
    {
        var actor = await views.RequireAsync(run: true, cancellationToken);
        var o = options.Value;
        var lead = await leads.GetLeadAsync(id, cancellationToken: cancellationToken) ?? throw new NotFoundException(NotFound);
        if (lead.PrivatePerson)
        {
            throw new BusinessRuleException(ErrorCodes.LeadPrivatePerson, "A deeper look isn't offered on a private person's request.");
        }

        if (await deeperLook.MatchesClientAsync(lead, cancellationToken))
        {
            throw new BusinessRuleException(ErrorCodes.LeadIsClient, "A deeper look isn't offered on a lead that matches an existing client.");
        }

        views.RequireConfigured(needsExa: false);
        await views.RequireIdleAsync(cancellationToken);
        var spent = await spending.SpentThisMonthAsync(ResearchService.LeadSearch, cancellationToken);
        var cap = LeadSearchCosts.CapFor(o.DeeperLookCapUsd, o.MonthCapUsd, spent);
        if (!LeadSearchCosts.Fits(o.Estimates.DeeperLookUsd, o.DeeperLookCapUsd, o.MonthCapUsd, spent))
        {
            throw new BusinessRuleException(ErrorCodes.LeadSearchOverCap,
                $"A deeper look could cost about ${LeadSearchViews.Usd(o.Estimates.DeeperLookUsd):0.00}, more than the ${LeadSearchViews.Usd(cap):0.00} left this month.");
        }

        var run = new LeadSearchRun
        {
            Kind = LeadSearchRunKind.DeeperLook,
            LeadId = lead.Id,
            StartedById = actor.UserId,
            Status = ResearchSearchStatus.Queued,
            EstimateUsd = o.Estimates.DeeperLookUsd,
            CapUsd = cap,
            QueuedAt = clock.UtcNow,
        };
        leads.AddRun(run);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        signal.Wake();
        return (await views.RunsAsync([run], cancellationToken))[0];
    }

    private async Task<LeadResponse> DescribeAsync(UserAccess actor, Lead lead, CancellationToken cancellationToken)
    {
        var today = clock.CompanyToday;
        var hits = await leads.HitsOfLeadAsync(lead.Id, cancellationToken);
        var names = lead.DecidedById is { } decidedBy ? await leads.NamesAsync([decidedBy], cancellationToken) : new Dictionary<long, string>();
        return new LeadResponse(
            lead.Id,
            lead.Url,
            lead.Organisation,
            lead.PrivatePerson,
            lead.Description,
            lead.Service,
            lead.Market,
            lead.City,
            lead.Language,
            lead.Stage,
            lead.Intent,
            LeadCheckRules.LabelOn(lead.Label, lead.Deadline, today),
            lead.LabelReason,
            lead.PublishedOn,
            lead.DateSource,
            lead.Deadline,
            lead.Score,
            lead.Status,
            lead.Note,
            lead.DecidedById is { } id && names.TryGetValue(id, out var name) ? new PersonRefResponse(id, name) : null,
            lead.DecidedAt,
            await ClientAsync(actor, lead, cancellationToken),
            lead.Evidence
                .OrderBy(e => e.Source).ThenBy(e => e.Id)
                .Select(e => new LeadEvidenceResponse(e.Id, e.Field, e.Quote, e.PageUrl, e.Confirmed, e.Source, e.CreatedAt))
                .ToList(),
            hits.Select(h => new LeadFoundByResponse(h.RunId, h.ObjectiveCode, h.Approach)).ToList(),
            lead.DeeperLookNote,
            lead.LookedIntoAt,
            actor.Has(PermissionCodes.LeadSearchRun) && !lead.PrivatePerson && lead.ClientId is null,
            LeadSearchViews.Usd(options.Value.Estimates.DeeperLookUsd),
            lead.CheckedAt);
    }

    /// <summary>The client a lead matched, named only to someone who may see it. A match whose client was deleted is none.</summary>
    private async Task<LeadClientResponse?> ClientAsync(UserAccess actor, Lead lead, CancellationToken cancellationToken)
    {
        if (lead.ClientId is not { } clientId || lead.ClientMatch is not { } match) return null;
        var client = (await leads.MatchedClientsAsync([clientId], cancellationToken)).GetValueOrDefault(clientId);
        if (client is null) return null;
        return actor.Has(PermissionCodes.ClientView) && actor.CanSee(client.DomainCode)
            ? new LeadClientResponse(match, client.Id, string.IsNullOrWhiteSpace(client.Organisation) ? client.Name : $"{client.Name} ({client.Organisation})")
            : new LeadClientResponse(match, null, null);
    }
}
