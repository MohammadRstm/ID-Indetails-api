using ID_Indetails.api.Business.LeadSearch;
using ID_Indetails.api.Business.Research;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.LeadSearch.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Research.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.LeadSearch.Implementation;

/// <summary>
/// One search (docs/lead-search.md, "How a search runs"): Exa on every active objective's queries, Claude searching the
/// web on the high-value ones, then triage, the check of the best pages, the rules, the client match and the score. Each
/// lead is saved the moment it is checked, so a run that stops keeps what it found. A page already checked by an earlier
/// search is never paid for again: the search only records that it found it once more.
/// </summary>
public sealed class LeadSearchPass(
    ILeadSearchRepository leads,
    IExaClient exa,
    IResearchClaude claude,
    IResearchSourceRegistry sources,
    IUnitOfWork unitOfWork,
    IClock clock,
    IOptions<LeadSearchOptions> options,
    ILogger<LeadSearchPass> logger)
{
    public const int MaxSnippetLength = 1200;

    public async Task RunAsync(LeadSearchRun run, CancellationToken cancellationToken)
    {
        var o = options.Value;
        var today = clock.CompanyToday;
        var settings = await leads.GetSettingsAsync(cancellationToken: cancellationToken);
        var context = new SearchContext(
            LeadSearchProfile.From(settings),
            settings.PagesToCheck,
            await sources.RulesAsync(cancellationToken),
            new ResearchBudget(ResearchService.LeadSearch, run.Id,
                [new ResearchCap(ResearchCapScope.Month, o.MonthCapUsd), new ResearchCap(ResearchCapScope.Search, run.CapUsd)]),
            today,
            today.AddDays(-o.SignalWindowDays),
            today.AddDays(-o.TenderWindowDays),
            new LeadRunGuard());
        var objectives = await leads.ListObjectivesAsync(activeOnly: true, cancellationToken);
        var candidates = new Dictionary<string, Candidate>(StringComparer.Ordinal);

        foreach (var objective in objectives)
        {
            await StopIfCancelledAsync(run, cancellationToken);
            await SearchExaAsync(objective, context, candidates, cancellationToken);
        }

        foreach (var objective in objectives.Where(x => x.HighValue))
        {
            await StopIfCancelledAsync(run, cancellationToken);
            await SearchClaudeAsync(objective, context, candidates, cancellationToken);
            run.ApproachA++;
        }

        run.Results = candidates.Count;
        var fresh = await RecordKnownPagesAsync(run, candidates, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await TriageAsync(run, fresh, context, cancellationToken);
        run.Kept = fresh.Count(c => LeadTriage.IsKept(c.Fit));
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var clients = await leads.ClientIdentitiesAsync(cancellationToken);
        foreach (var candidate in LeadTriage.PickForCheck(fresh, c => c.Fit, c => c.Hits.Count, c => c.Key, context.PagesToCheck))
        {
            await StopIfCancelledAsync(run, cancellationToken);
            if (await CheckAsync(run, candidate, context, clients, cancellationToken) is not { } lead) continue;
            run.Checked++;
            if (LeadCheckRules.IsQualified(lead.Label)) run.Qualified++;
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task SearchExaAsync(
        LeadObjective objective, SearchContext context, Dictionary<string, Candidate> candidates, CancellationToken cancellationToken)
    {
        var o = options.Value;
        foreach (var query in LeadObjectiveRules.Queries(objective.Queries))
        {
            var request = new ExaSearchRequest(query, o.ExaNumResults, context.SignalsSince, objective.Market, objective.Brief, o.ExaTextMaxCharacters);
            var (ok, results) = await context.Guard.TryAsync(() => exa.SearchAsync(context.Budget, "exa_search", request, cancellationToken));
            if (!ok) continue;
            foreach (var result in results)
            {
                var snippet = string.Join("\n", new[] { result.Highlights, result.Text }.Where(t => t.Length > 0));
                Add(candidates, context, result.Url, result.Title, snippet, result.PublishedDate, objective, LeadApproach.ExaSearch);
            }
        }
    }

    private async Task SearchClaudeAsync(
        LeadObjective objective, SearchContext context, Dictionary<string, Candidate> candidates, CancellationToken cancellationToken)
    {
        var o = options.Value;
        var loop = o.ApproachA;
        var (ok, result) = await context.Guard.TryAsync(() => claude.RunUntilRecordedAsync(
            context.Budget,
            new ResearchClaudeCall("approach_a", o.Models.Search, loop.MaxTokens, o.Estimates.ApproachATripUsd, o.Models.Effort),
            LeadSearchPrompts.SearchSystem(context.Profile, context.Today),
            LeadSearchPrompts.ApproachAUser(objective, context.Profile, context.SignalsSince, context.TendersSince),
            new ResearchWebTools(loop.MaxSearches, loop.MaxFetches, loop.MaxFetchTokens, context.Blocked),
            new ResearchRecordingTool(LeadSearchPrompts.RecordLeads, "Record every lead found for this objective, once, at the end.",
                LeadSearchPrompts.LeadListSchema(context.Profile)),
            loop.MaxRoundTrips,
            cancellationToken));
        if (!ok || result.Recorded is not { } recorded) return;
        foreach (var lead in LeadJson.Array(recorded, "leads"))
        {
            var claim = $"{LeadJson.Str(lead, "evidence_quote")}\n{LeadJson.Str(lead, "description")} (stage: {LeadJson.Str(lead, "stage")}, "
                        + $"intent: {LeadJson.Str(lead, "intent")}, deadline: {LeadJson.Str(lead, "deadline")})";
            Add(candidates, context, LeadJson.Str(lead, "source_url"), LeadJson.Str(lead, "organisation"), claim,
                LeadJson.Str(lead, "published_date"), objective, LeadApproach.ClaudeSearch);
        }
    }

    /// <summary>Adds a result, merged with others for the same page. Sites that may not be read are left out here, for free.</summary>
    private static void Add(
        Dictionary<string, Candidate> candidates, SearchContext context, string url, string title, string snippet, string? date,
        LeadObjective objective, LeadApproach approach)
    {
        if (!ResearchUrls.IsWebAddress(url) || !ResearchSourceRules.MayRead(url, context.Rules)) return;
        var key = ResearchUrls.Canonical(url);
        if (key.Length > ResearchUrls.MaxLength) return;
        if (!candidates.TryGetValue(key, out var candidate))
        {
            candidate = new Candidate(key, url.Trim(), objective);
            candidates[key] = candidate;
        }

        if (candidate.Title.Length == 0) candidate.Title = title;
        if (snippet.Length > candidate.Snippet.Length) candidate.Snippet = snippet.Length > MaxSnippetLength ? snippet[..MaxSnippetLength] : snippet;
        candidate.Date ??= string.IsNullOrWhiteSpace(date) ? null : date;
        if (!candidate.Hits.Contains((objective.Id, approach))) candidate.Hits.Add((objective.Id, approach));
    }

    /// <summary>Records this search's finds of pages already checked, and returns the pages that are new.</summary>
    private async Task<List<Candidate>> RecordKnownPagesAsync(
        LeadSearchRun run, Dictionary<string, Candidate> candidates, CancellationToken cancellationToken)
    {
        var known = await leads.LeadIdsByHashAsync(candidates.Values.Select(c => c.Hash).ToList(), cancellationToken);
        leads.AddHits(candidates.Values
            .Where(c => known.ContainsKey(c.Hash))
            .SelectMany(c => c.Hits.Select(h => new LeadHit { LeadId = known[c.Hash], RunId = run.Id, ObjectiveId = h.ObjectiveId, Approach = h.Approach })));
        return candidates.Values.Where(c => !known.ContainsKey(c.Hash)).OrderBy(c => c.Key, StringComparer.Ordinal).ToList();
    }

    private async Task TriageAsync(LeadSearchRun run, List<Candidate> fresh, SearchContext context, CancellationToken cancellationToken)
    {
        var o = options.Value;
        var system = LeadSearchPrompts.TriageSystem(context.Profile, context.SignalsSince);
        foreach (var batch in fresh.Chunk(o.TriageBatchSize))
        {
            await StopIfCancelledAsync(run, cancellationToken);
            var items = batch.Select(c => new TriageItem(
                LeadSearchPrompts.FoundFor(c.FirstObjective, context.Profile, context.SignalsSince, context.TendersSince),
                c.Url, c.Title, c.Date, c.Snippet)).ToList();
            var (ok, reply) = await context.Guard.TryAsync(() => claude.StructuredAsync(
                context.Budget,
                new ResearchClaudeCall("triage", o.Models.Triage, o.TriageMaxTokens, o.Estimates.TriageTripUsd),
                system,
                LeadSearchPrompts.TriageUser(items),
                LeadSearchPrompts.TriageSchema(),
                cancellationToken));

            // a batch triage couldn't read is dropped rather than checked unread
            var fits = ok ? LeadTriage.Fits(reply, batch.Length) : new int[batch.Length];
            for (var i = 0; i < batch.Length; i++) batch[i].Fit = fits[i];
        }
    }

    private async Task<Lead?> CheckAsync(
        LeadSearchRun run, Candidate candidate, SearchContext context, IReadOnlyList<ClientIdentity> clients, CancellationToken cancellationToken)
    {
        var o = options.Value;
        var loop = o.Check;
        var (ok, result) = await context.Guard.TryAsync(() => claude.RunUntilRecordedAsync(
            context.Budget,
            new ResearchClaudeCall("check", o.Models.Check, loop.MaxTokens, o.Estimates.CheckTripUsd, o.Models.Effort),
            LeadSearchPrompts.CheckSystem(context.Profile, context.Today),
            LeadSearchPrompts.CheckUser(candidate.Url, candidate.Title, candidate.Snippet,
                LeadSearchPrompts.FoundFor(candidate.FirstObjective, context.Profile, context.SignalsSince, context.TendersSince)),
            new ResearchWebTools(0, loop.MaxFetches, loop.MaxFetchTokens, context.Blocked),
            new ResearchRecordingTool(LeadSearchPrompts.RecordCheck, "Record the check of this candidate, once, at the end.",
                LeadSearchPrompts.CheckSchema(context.Profile)),
            loop.MaxRoundTrips,
            cancellationToken));
        if (!ok) return null;

        var pages = result.Pages.Where(p => !p.Failed).Select(p => new ReadPage(p.Url, p.Text)).ToList();
        var verdict = result.Recorded is { } recorded
            ? LeadCheckRules.Apply(LeadCheckRecord.Parse(recorded), candidate.Url, candidate.Date, pages,
                url => ResearchSourceRules.MayQuote(url, context.Rules), context.Profile, context.Today)
            : Unrecorded(candidate, context.Today);
        if (result.Recorded is null)
        {
            logger.LogInformation("A Lead Search check recorded nothing ({Problem}); the page is kept as unverifiable.", result.Problem);
        }

        var match = LeadClientMatching.Match(verdict.Organisation, candidate.Url, verdict.BusinessContact, clients);
        var now = clock.UtcNow;
        var lead = new Lead
        {
            Url = candidate.Url,
            UrlKey = candidate.Key,
            UrlHash = candidate.Hash,
            Organisation = verdict.Organisation,
            PrivatePerson = verdict.PrivatePerson,
            Description = verdict.Description,
            Service = verdict.Service,
            Market = verdict.Market,
            City = verdict.City,
            Language = candidate.FirstObjective.Language,
            Stage = verdict.Stage,
            Intent = verdict.Intent,
            Label = verdict.Label,
            LabelReason = verdict.LabelReason,
            PublishedOn = verdict.PublishedOn,
            DateSource = verdict.DateSource,
            Deadline = verdict.Deadline,
            Score = LeadScoring.Score(verdict.Intent, verdict.Stage, verdict.PublishedOn, context.Today),
            ClientId = match?.ClientId,
            ClientMatch = match?.Match,
            CheckedAt = now,
            CreatedAt = now,
            UpdatedAt = now,
            Evidence = verdict.Evidence.Select(q => new LeadEvidence
            {
                Field = q.Field, Quote = q.Quote, PageUrl = q.PageUrl, Confirmed = q.Confirmed, Source = LeadEvidenceSource.Check,
                RunId = run.Id, CreatedAt = now,
            }).ToList(),
            Hits = candidate.Hits.Select(h => new LeadHit { RunId = run.Id, ObjectiveId = h.ObjectiveId, Approach = h.Approach }).ToList(),
        };
        leads.AddLead(lead);
        return lead;
    }

    /// <summary>A check that ended without recording anything: kept as unverifiable, so the page isn't paid for twice.</summary>
    private static LeadVerdict Unrecorded(Candidate candidate, DateOnly today)
    {
        var (publishedOn, source) = LeadCheckRules.Published(null, candidate.Date, today);
        return new LeadVerdict(LeadLabel.Unverifiable, "The check ended without a result.", null, false, null, null, null, null,
            LeadStage.Unknown, LeadIntent.None, publishedOn, source, null, [], null);
    }

    private async Task StopIfCancelledAsync(LeadSearchRun run, CancellationToken cancellationToken)
    {
        if (await leads.CancelRequestedAsync(run.Id, cancellationToken)) throw new LeadRunCancelledException();
    }

    private sealed record SearchContext(
        LeadSearchProfile Profile,
        int PagesToCheck,
        IReadOnlyList<ResearchSourceRules.Rule> Rules,
        ResearchBudget Budget,
        DateOnly Today,
        DateOnly SignalsSince,
        DateOnly TendersSince,
        LeadRunGuard Guard)
    {
        public IReadOnlyList<string> Blocked { get; } = Rules.Where(r => !r.MayRead).Select(r => r.Domain).ToList();
    }

    /// <summary>
    /// One page the searches returned, merged across objectives and approaches. Its title, snippet and date are the
    /// provider's: they are read by triage and the check, then dropped with it.
    /// </summary>
    private sealed class Candidate(string key, string url, LeadObjective firstObjective)
    {
        public string Key { get; } = key;

        public string Hash { get; } = ResearchUrls.Hash(key);

        public string Url { get; } = url;

        public LeadObjective FirstObjective { get; } = firstObjective;

        public string Title { get; set; } = "";

        public string Snippet { get; set; } = "";

        public string? Date { get; set; }

        public int Fit { get; set; }

        public List<(long ObjectiveId, LeadApproach Approach)> Hits { get; } = [];
    }
}
