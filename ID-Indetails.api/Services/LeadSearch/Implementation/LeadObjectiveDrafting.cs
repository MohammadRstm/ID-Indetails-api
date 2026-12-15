using ID_Indetails.api.Business.LeadSearch;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.LeadSearch.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Research.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.LeadSearch.Implementation;

/// <summary>
/// A drafting run (docs/lead-search.md, "Drafting objectives"): one Claude call with no tools is given the profile and
/// the objectives' own wording, nothing else, and drafts objectives for one market and language or for the gaps. Each
/// draft is checked like a hand-made objective, repeats are dropped, and what is left is added switched off and needing
/// review, for a person to switch on or discard. A cancelled or failed run adds nothing.
/// </summary>
public sealed class LeadObjectiveDrafting(
    ILeadSearchRepository leads,
    IResearchClaude claude,
    IClock clock,
    IOptions<LeadSearchOptions> options)
{
    public const string Purpose = "objective_drafts";

    public async Task RunAsync(LeadSearchRun run, CancellationToken cancellationToken)
    {
        var o = options.Value;
        var profile = LeadSearchProfile.From(await leads.GetSettingsAsync(cancellationToken: cancellationToken));
        var objectives = await leads.ListObjectivesAsync(activeOnly: false, cancellationToken);
        // the profile may have changed since the run was asked for
        if (run.Market is { } asked && !profile.Markets.Any(m => m.Code == asked && m.Languages.Contains(run.Language!)))
        {
            throw new LeadRunNotAllowedException();
        }

        await StopIfCancelledAsync(run, cancellationToken);
        var gaps = LeadObjectiveDraftRules.Gaps(LeadObjectiveDraftRules.Pairs(profile, objectives));
        var budget = new ResearchBudget(ResearchService.LeadSearch, run.Id,
            [new ResearchCap(ResearchCapScope.Month, o.MonthCapUsd), new ResearchCap(ResearchCapScope.Search, run.CapUsd)]);
        var (ok, answer) = await new LeadRunGuard().TryAsync(() => claude.StructuredAsync(
            budget,
            new ResearchClaudeCall(Purpose, o.Models.Draft, o.DraftMaxTokens, o.Estimates.DraftTripUsd, o.Models.Effort),
            LeadSearchPrompts.DraftSystem(profile),
            LeadSearchPrompts.DraftUser(profile, objectives, gaps, run.Market, run.Language, run.Objectives),
            LeadSearchPrompts.DraftSchema(profile),
            cancellationToken));
        if (!ok) throw new LeadRunStoppedException(LeadSearchStopReason.ProviderUnavailable);

        // cancelled while Claude wrote: what it wrote is paid for, but nothing is added
        await StopIfCancelledAsync(run, cancellationToken);
        var drafts = LeadObjectiveDraftRules.Read(answer);
        var kept = LeadObjectiveDraftRules.Keep(drafts, profile, objectives, run.Market, run.Language, run.Objectives);
        var codes = LeadObjectiveDraftRules.Codes(objectives.Select(x => x.Code).ToList(), kept.Select(d => d.Language).ToList());
        var now = clock.UtcNow;
        for (var i = 0; i < kept.Count; i++)
        {
            var draft = kept[i];
            leads.AddObjective(new LeadObjective
            {
                Code = codes[i],
                Market = draft.Market,
                Language = draft.Language,
                Dialect = draft.Dialect,
                City = draft.City,
                Category = draft.Category,
                Window = draft.Window,
                Intent = draft.Intent,
                Brief = draft.Brief,
                Queries = System.Text.Json.JsonSerializer.Serialize(draft.Queries, LeadSearchProfile.Json),
                Active = false,
                HighValue = false,
                NeedsReview = true,
                DraftedByRunId = run.Id,
                CreatedAt = now,
                UpdatedAt = now,
            });
        }

        run.Results = drafts.Count;
        run.Kept = kept.Count;
    }

    private async Task StopIfCancelledAsync(LeadSearchRun run, CancellationToken cancellationToken)
    {
        if (await leads.CancelRequestedAsync(run.Id, cancellationToken)) throw new LeadRunCancelledException();
    }
}
