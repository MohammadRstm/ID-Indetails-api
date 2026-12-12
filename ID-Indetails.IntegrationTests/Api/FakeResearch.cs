using System.Text.Json;
using System.Text.RegularExpressions;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Services.Research.Abstraction;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// Exa and the research Claude calls, answered by the tests: nothing reaches a paid provider. Each call still holds room
/// under its budget's caps and records a cost in the real ledger, so the caps stop a search as they would. Every text
/// that would have been sent to a provider is kept in <see cref="Sent"/>.
/// </summary>
public sealed partial class FakeResearch : IExaClient, IResearchClaude
{
    private readonly Lock _gate = new();
    private readonly List<string> _sent = [];

    /// <summary>The ledger the calls hold and record in: the API's own, set by the test once the API is built.</summary>
    public IResearchSpending? Spending { get; set; }

    /// <summary>What every Exa search returns.</summary>
    public List<ExaResult> Results { get; } = [];

    /// <summary>The text the check reads at each address; null for a page that came back without text (a PDF).</summary>
    public Dictionary<string, string?> Pages { get; } = [];

    /// <summary>What the check records for each address. An address without one ends with nothing recorded.</summary>
    public Dictionary<string, object> Checks { get; } = [];

    /// <summary>What the deeper look records, and the pages it read.</summary>
    public object? DeeperLook { get; set; }

    public List<(string Url, string Text)> DeeperLookPages { get; } = [];

    /// <summary>What drafting answers; null for an answer with nothing in it.</summary>
    public object? Drafts { get; set; }

    public decimal CostUsd { get; set; } = 0.001m;

    public decimal CheckCostUsd { get; set; } = 0.001m;

    public IReadOnlyList<string> Sent
    {
        get
        {
            lock (_gate) return _sent.ToList();
        }
    }

    public void Reset()
    {
        lock (_gate) _sent.Clear();
        Results.Clear();
        Pages.Clear();
        Checks.Clear();
        DeeperLook = null;
        DeeperLookPages.Clear();
        Drafts = null;
        CostUsd = 0.001m;
        CheckCostUsd = 0.001m;
    }

    public async Task<IReadOnlyList<ExaResult>> SearchAsync(
        ResearchBudget budget, string purpose, ExaSearchRequest request, CancellationToken cancellationToken = default)
    {
        Send(request.Query, request.HighlightsQuery);
        await SpendAsync(budget, ResearchProvider.Exa, purpose, null, 0.007m, CostUsd, cancellationToken);
        return Results.ToList();
    }

    public async Task<JsonElement?> StructuredAsync(
        ResearchBudget budget, ResearchClaudeCall call, string system, string user, JsonElement schema, CancellationToken cancellationToken = default)
    {
        Send(system, user);
        await SpendAsync(budget, ResearchProvider.Anthropic, call.Purpose, call.Model, call.EstimateUsd, CostUsd, cancellationToken);
        if (call.Purpose == "objective_drafts")
        {
            return Drafts is null ? null : Element(Drafts);
        }

        // triage: every result is worth checking
        var count = ResultIndex().Matches(user).Count;
        return Element(new { decisions = Enumerable.Range(0, count).Select(i => new { index = i, fit = 9, reason = "A fit." }) });
    }

    public async Task<ResearchLoopResult> RunUntilRecordedAsync(
        ResearchBudget budget, ResearchClaudeCall call, string system, string user, ResearchWebTools tools, ResearchRecordingTool record,
        int maxRoundTrips, CancellationToken cancellationToken = default)
    {
        Send(system, user);
        var cost = call.Purpose == "check" ? CheckCostUsd : CostUsd;
        await SpendAsync(budget, ResearchProvider.Anthropic, call.Purpose, call.Model, call.EstimateUsd, cost, cancellationToken);

        switch (call.Purpose)
        {
            case "check":
                var url = CandidateUrl().Match(user).Groups[1].Value;
                var pages = Pages.TryGetValue(url, out var text) ? new[] { new ResearchFetchedPage(url, text, false) } : [];
                return Checks.TryGetValue(url, out var recorded)
                    ? new ResearchLoopResult(Element(recorded), pages, 1, 0, pages.Length, cost, null)
                    : new ResearchLoopResult(null, pages, 1, 0, pages.Length, cost, "ended without recording");
            case "deeper_look":
                return new ResearchLoopResult(
                    DeeperLook is null ? null : Element(DeeperLook),
                    DeeperLookPages.Select(p => new ResearchFetchedPage(p.Url, p.Text, false)).ToList(),
                    1, 1, DeeperLookPages.Count, cost, DeeperLook is null ? "ended without recording" : null);
            default:
                // approach A finds nothing the Exa searches didn't
                return new ResearchLoopResult(Element(new { leads = Array.Empty<object>() }), [], 1, 1, 0, cost, null);
        }
    }

    private void Send(params string?[] texts)
    {
        lock (_gate) _sent.AddRange(texts.Where(t => !string.IsNullOrEmpty(t))!);
    }

    private async Task SpendAsync(
        ResearchBudget budget, ResearchProvider provider, string purpose, string? model, decimal estimateUsd, decimal costUsd,
        CancellationToken cancellationToken)
    {
        var spending = Spending ?? throw new InvalidOperationException("Set FakeResearch.Spending before a search runs.");
        using var hold = await spending.HoldAsync(budget, estimateUsd, cancellationToken);
        await spending.RecordAsync(hold, new ResearchCostEntry(provider, purpose, model, costUsd, Estimated: false), cancellationToken);
    }

    private static JsonElement Element(object value) => JsonSerializer.SerializeToElement(value);

    [GeneratedRegex("<result index=\"\\d+\">")]
    private static partial Regex ResultIndex();

    [GeneratedRegex(@"Candidate URL: (\S+)")]
    private static partial Regex CandidateUrl();
}
