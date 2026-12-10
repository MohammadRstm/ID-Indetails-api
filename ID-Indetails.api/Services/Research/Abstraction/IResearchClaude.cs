using System.Text.Json;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Services.Research.Abstraction;

/// <summary>
/// One kind of Claude call: the step it serves, the model, its reply's length, the room it holds per round trip, and its
/// effort (<c>low</c>, <c>medium</c>, <c>high</c>; null for the model's default).
/// </summary>
public sealed record ResearchClaudeCall(string Purpose, string Model, int MaxTokens, decimal EstimateUsd, string? Effort = null);

/// <summary>
/// What a tool loop may use besides its one recording tool: Anthropic's web search and web fetch, each limited in uses.
/// Sites the source registry marks unreadable are passed as blocked, so the model can't search or fetch them.
/// </summary>
public sealed record ResearchWebTools(
    int MaxSearches,
    int MaxFetches,
    int MaxFetchTokens,
    IReadOnlyList<string> BlockedDomains);

/// <summary>The one tool a loop ends on: the model records its answer as the tool's input, in a strict schema.</summary>
public sealed record ResearchRecordingTool(string Name, string Description, JsonElement Schema);

/// <summary>A page web fetch read: its text when it came as text (HTML pages), null for a PDF or a failed fetch.</summary>
public sealed record ResearchFetchedPage(string Url, string? Text, bool Failed);

/// <summary>
/// How a tool loop ended: the recording tool's input, or null with the reason (<see cref="Problem"/>); the pages fetched
/// on the way, so quotes can be checked against what was read; and what it cost.
/// </summary>
public sealed record ResearchLoopResult(
    JsonElement? Recorded,
    IReadOnlyList<ResearchFetchedPage> Pages,
    int Trips,
    int WebSearches,
    int WebFetches,
    decimal CostUsd,
    string? Problem);

/// <summary>
/// The Claude calls research services make, each with the service's own Anthropic key, each round trip held under the
/// budget's caps first and recorded in the ledger once it returns (<see cref="IResearchSpending"/>). What a page says is
/// untrusted: the models can only search, fetch and record, never reach Hourline.
/// <para>
/// A call that can't be made, times out or meets a failing or limiting provider throws <c>ServiceUnavailableException</c>
/// (<c>research_unavailable</c>); one the provider refuses (a missing or bad key, an exhausted account) throws
/// <see cref="ResearchRefusedException"/>; a cap that would be passed throws <see cref="ResearchCapReachedException"/>.
/// </para>
/// </summary>
public interface IResearchClaude
{
    /// <summary>One call with no tools, answered in <paramref name="schema"/>. Null when the model answered nothing (a refusal).</summary>
    Task<JsonElement?> StructuredAsync(
        ResearchBudget budget, ResearchClaudeCall call, string system, string user, JsonElement schema,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs a conversation until the model calls <paramref name="record"/>, ends without it, or runs out of
    /// <paramref name="maxRoundTrips"/>. A paused turn (a long search or fetch on Anthropic's side) is sent back as it came.
    /// </summary>
    Task<ResearchLoopResult> RunUntilRecordedAsync(
        ResearchBudget budget, ResearchClaudeCall call, string system, string user, ResearchWebTools tools, ResearchRecordingTool record,
        int maxRoundTrips, CancellationToken cancellationToken = default);
}

/// <summary>A provider refused a call: a missing or bad key, or an account out of credit. Retrying won't help.</summary>
public sealed class ResearchRefusedException(ResearchProvider provider, int status)
    : Exception($"{provider} refused the call ({status}).")
{
    public ResearchProvider Provider { get; } = provider;

    public int Status { get; } = status;
}
