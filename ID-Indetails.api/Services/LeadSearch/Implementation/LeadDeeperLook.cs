using ID_Indetails.api.Business.LeadSearch;
using ID_Indetails.api.Business.Research;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.LeadSearch.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Research.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.LeadSearch.Implementation;

/// <summary>
/// A deeper look at one lead (docs/lead-search.md, "The deeper look"): Claude searches around it with web search and web
/// fetch, and what it finds is added to the lead, each quote with the page it came from, under the same quote rules as
/// the check. It sends out only what the lead's own page said, and never runs on a lead that matches a client.
/// </summary>
public sealed class LeadDeeperLook(
    ILeadSearchRepository leads,
    IResearchClaude claude,
    IResearchSourceRegistry sources,
    IClock clock,
    IOptions<LeadSearchOptions> options)
{
    public const int MaxNoteLength = 2000;

    public async Task RunAsync(LeadSearchRun run, CancellationToken cancellationToken)
    {
        var o = options.Value;
        var lead = run.LeadId is { } leadId ? await leads.GetLeadAsync(leadId, forUpdate: true, cancellationToken) : null;
        // checked again here, against today's clients, so no client's name goes out
        if (lead is null || lead.PrivatePerson || await MatchesClientAsync(lead, cancellationToken))
        {
            throw new LeadRunNotAllowedException();
        }

        var today = clock.CompanyToday;
        var profile = LeadSearchProfile.From(await leads.GetSettingsAsync(cancellationToken: cancellationToken));
        var rules = await sources.RulesAsync(cancellationToken);
        var budget = new ResearchBudget(ResearchService.LeadSearch, run.Id,
            [new ResearchCap(ResearchCapScope.Month, o.MonthCapUsd), new ResearchCap(ResearchCapScope.Search, run.CapUsd)]);
        var loop = o.DeeperLook;
        var (ok, result) = await new LeadRunGuard().TryAsync(() => claude.RunUntilRecordedAsync(
            budget,
            new ResearchClaudeCall("deeper_look", o.Models.Search, loop.MaxTokens, o.Estimates.DeeperLookTripUsd, o.Models.Effort),
            LeadSearchPrompts.DeeperLookSystem(profile, today),
            LeadSearchPrompts.DeeperLookUser(new DeeperLookSubject(
                lead.Url, lead.Organisation, lead.Description, profile.MarketName(lead.Market), lead.City, lead.Stage, lead.Deadline)),
            new ResearchWebTools(loop.MaxSearches, loop.MaxFetches, loop.MaxFetchTokens, rules.Where(r => !r.MayRead).Select(r => r.Domain).ToList()),
            new ResearchRecordingTool(LeadSearchPrompts.RecordFindings, "Record what you found about this opportunity, once, at the end.",
                LeadSearchPrompts.DeeperLookSchema()),
            loop.MaxRoundTrips,
            cancellationToken));
        if (!ok) throw new LeadRunStoppedException(LeadSearchStopReason.ProviderUnavailable);

        var now = clock.UtcNow;
        var pages = result.Pages.Where(p => !p.Failed).Select(p => new ReadPage(p.Url, p.Text)).ToList();
        var quotes = result.Recorded is { } recorded
            ? LeadCheckRules.KeepQuotes(LeadJson.Quotes(recorded, "evidence"), lead.Url, pages, url => ResearchSourceRules.MayQuote(url, rules))
            : [];
        leads.AddEvidence(quotes.Select(q => new LeadEvidence
        {
            LeadId = lead.Id, Field = q.Field, Quote = q.Quote, PageUrl = q.PageUrl, Confirmed = q.Confirmed,
            Source = LeadEvidenceSource.DeeperLook, RunId = run.Id, CreatedAt = now,
        }));

        // a deadline is taken only when the lead had none and a quote from a page read backs it
        if (lead.Deadline is null && result.Recorded is { } found && LeadCheckRules.Date(LeadJson.Str(found, "deadline")) is { } deadline
            && quotes.Any(q => q.Field == "deadline"))
        {
            lead.Deadline = deadline;
            if (LeadCheckRules.IsQualified(lead.Label) && deadline < today)
            {
                lead.Label = LeadLabel.Expired;
                lead.LabelReason = LeadCheckRules.Clean($"A deeper look found the deadline ({deadline:yyyy-MM-dd}) has passed. {lead.LabelReason}",
                    LeadSearchRules.MaxLabelReasonLength);
            }
        }

        var summary = result.Recorded is { } answer ? LeadCheckRules.Clean(LeadJson.Str(answer, "summary"), MaxNoteLength) : null;
        lead.DeeperLookNote = summary ?? "The deeper look found nothing it could show from a page.";
        lead.LookedIntoAt = now;
        lead.UpdatedAt = now;
        run.Checked = pages.Count;
        run.Results = quotes.Count;
    }

    /// <summary>Whether the lead's organisation, page or contact matches a client now, surely or possibly.</summary>
    public async Task<bool> MatchesClientAsync(Lead lead, CancellationToken cancellationToken)
        => lead.ClientId is not null
           || LeadClientMatching.Match(lead.Organisation, lead.Url, null, await leads.ClientIdentitiesAsync(cancellationToken)) is not null;
}
