using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Auth;
using ID_Indetails.api.Business.LeadSearch;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.LeadSearch;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.LeadSearch.Abstraction;
using ID_Indetails.api.Services.Auth.Abstraction;
using ID_Indetails.api.Services.Research.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.LeadSearch.Implementation;

/// <summary>What Lead Search's services share: the caller's access, the month's spend, the providers' keys and run views.</summary>
public sealed class LeadSearchViews(
    ILeadSearchRepository leads,
    IResearchSpending spending,
    IResearchAnthropicClients anthropic,
    IPermissionService permissions,
    ICurrentUser currentUser,
    IOptions<LeadSearchOptions> options,
    IOptions<ResearchOptions> research)
{
    public Task<UserAccess> AccessAsync(CancellationToken cancellationToken)
        => permissions.GetAccessAsync(currentUser.Id, cancellationToken);

    /// <summary>The caller, once they may see Lead Search (and run it, with <paramref name="run"/>); otherwise 403.</summary>
    public async Task<UserAccess> RequireAsync(bool run, CancellationToken cancellationToken)
        => (await AccessAsync(cancellationToken)).Require(run ? PermissionCodes.LeadSearchRun : PermissionCodes.LeadSearchView);

    public async Task<LeadSearchMonthResponse> MonthAsync(CancellationToken cancellationToken)
    {
        var spent = await spending.SpentThisMonthAsync(ResearchService.LeadSearch, cancellationToken);
        var cap = options.Value.MonthCapUsd;
        return new LeadSearchMonthResponse(Usd(spent), cap, Usd(LeadSearchCosts.MonthLeft(cap, spent)));
    }

    /// <summary>Whether the providers a run needs have keys: Anthropic always, Exa for a search.</summary>
    public bool Configured(bool needsExa)
        => anthropic.IsConfigured(ResearchService.LeadSearch)
           && (!needsExa || (research.Value.Exa.Enabled && !string.IsNullOrWhiteSpace(research.Value.Exa.ApiKey)));

    public void RequireConfigured(bool needsExa)
    {
        if (!Configured(needsExa))
        {
            throw new ServiceUnavailableException(ErrorCodes.ResearchNotConfigured, "Lead Search has no provider keys on the server yet.");
        }
    }

    public async Task RequireIdleAsync(CancellationToken cancellationToken)
    {
        if (await leads.ActiveRunAsync(cancellationToken) is not null)
        {
            throw new ConflictException(ErrorCodes.LeadSearchBusy, "A search or deeper look is already running. Try again when it ends.");
        }
    }

    public async Task<IReadOnlyList<LeadSearchRunResponse>> RunsAsync(IReadOnlyList<LeadSearchRun> runs, CancellationToken cancellationToken)
    {
        var names = await leads.NamesAsync(runs.Select(r => r.StartedById).Distinct().ToList(), cancellationToken);
        return runs.Select(r => Run(r, names)).ToList();
    }

    public static LeadSearchRunResponse Run(LeadSearchRun run, IReadOnlyDictionary<long, string> names) => new(
        run.Id,
        run.Kind,
        run.LeadId,
        run.Market,
        run.Language,
        names.TryGetValue(run.StartedById, out var name) ? new PersonRefResponse(run.StartedById, name) : null,
        run.Status,
        run.StopReason,
        Usd(run.EstimateUsd),
        Usd(run.CapUsd),
        Usd(run.SpentUsd),
        run.Objectives,
        run.ApproachA,
        run.Results,
        run.Kept,
        run.Checked,
        run.Qualified,
        run.CancelRequested,
        run.QueuedAt,
        run.StartedAt,
        run.FinishedAt);

    public static decimal Usd(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);
}
