using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Response.LeadSearch;

/// <summary>
/// A lead in the list. <paramref name="Label"/> reads expired once a qualified lead's deadline has passed.
/// <paramref name="ClientMatch"/> says whether the organisation is an existing client, without naming it.
/// </summary>
public sealed record LeadSummaryResponse(
    long Id,
    string Url,
    string? Organisation,
    bool PrivatePerson,
    string? Market,
    string? Language,
    LeadService? Service,
    LeadStage Stage,
    LeadIntent Intent,
    LeadLabel Label,
    DateOnly? Deadline,
    DateOnly? PublishedOn,
    LeadDateSource? DateSource,
    decimal Score,
    LeadStatus Status,
    LeadClientMatch? ClientMatch,
    DateTime CheckedAt);

public sealed record LeadsResponse(IReadOnlyList<LeadSummaryResponse> Items, int Total, int Page, int PageSize);

/// <summary>A quote behind a lead: the field it supports, the words in the page's own language, and the page.</summary>
public sealed record LeadEvidenceResponse(long Id, string Field, string Quote, string PageUrl, bool Confirmed, LeadEvidenceSource Source, DateTime CreatedAt);

/// <summary>A search and objective that found the lead.</summary>
public sealed record LeadFoundByResponse(long RunId, string ObjectiveCode, LeadApproach Approach);

/// <summary>
/// The existing client a lead matched. <paramref name="ClientId"/> and <paramref name="Name"/> are given only to someone
/// who may see that client; anyone else sees only that it is one.
/// </summary>
public sealed record LeadClientResponse(LeadClientMatch Match, long? ClientId, string? Name);

/// <summary>
/// One lead, with its quotes beside the fields they support. A deeper look may be started when
/// <paramref name="CanLookDeeper"/> is true, at about <paramref name="DeeperLookEstimateUsd"/>.
/// </summary>
public sealed record LeadResponse(
    long Id,
    string Url,
    string? Organisation,
    bool PrivatePerson,
    string? Description,
    LeadService? Service,
    string? Market,
    string? City,
    string? Language,
    LeadStage Stage,
    LeadIntent Intent,
    LeadLabel Label,
    string? LabelReason,
    DateOnly? PublishedOn,
    LeadDateSource? DateSource,
    DateOnly? Deadline,
    decimal Score,
    LeadStatus Status,
    string? Note,
    PersonRefResponse? DecidedBy,
    DateTime? DecidedAt,
    LeadClientResponse? Client,
    IReadOnlyList<LeadEvidenceResponse> Evidence,
    IReadOnlyList<LeadFoundByResponse> FoundBy,
    string? DeeperLookNote,
    DateTime? LookedIntoAt,
    bool CanLookDeeper,
    decimal DeeperLookEstimateUsd,
    DateTime CheckedAt);

/// <summary>A search or a deeper look: where it stands, what it found and what it spent, in USD.</summary>
/// <param name="Market">The market a drafting run drafts for, with <paramref name="Language"/>; null for the gaps and other runs.</param>
/// <param name="Objectives">The objectives a search searched; for a drafting run, the most drafts it may add.</param>
/// <param name="Results">Pages a search found; for a drafting run, the drafts Claude wrote.</param>
/// <param name="Kept">Pages triage kept; for a drafting run, the drafts added.</param>
public sealed record LeadSearchRunResponse(
    long Id,
    LeadSearchRunKind Kind,
    long? LeadId,
    string? Market,
    string? Language,
    PersonRefResponse? StartedBy,
    ResearchSearchStatus Status,
    LeadSearchStopReason? StopReason,
    decimal EstimateUsd,
    decimal CapUsd,
    decimal SpentUsd,
    int Objectives,
    int ApproachA,
    int Results,
    int Kept,
    int Checked,
    int Qualified,
    bool CancelRequested,
    DateTime QueuedAt,
    DateTime? StartedAt,
    DateTime? FinishedAt);

/// <summary>What Lead Search spent this calendar month (UTC), against its cap.</summary>
public sealed record LeadSearchMonthResponse(decimal SpentUsd, decimal CapUsd, decimal LeftUsd);

public sealed record LeadSearchRunsResponse(
    IReadOnlyList<LeadSearchRunResponse> Items, int Total, int Page, int PageSize, LeadSearchMonthResponse Month, bool CanRun);

/// <summary>One run and what it spent with each provider. A running one's spend so far is read from the ledger.</summary>
public sealed record LeadSearchRunDetailResponse(LeadSearchRunResponse Run, decimal AnthropicUsd, decimal ExaUsd);

/// <summary>
/// What a search would do and cost, shown before it starts: each step's estimate, the most it may spend (its cap, or what
/// is left of the month's when that is less), and whether it can start now. <paramref name="Blocker"/> is the error code
/// it would be refused with (<c>lead_search_busy</c>, <c>lead_search_over_cap</c>, <c>research_not_configured</c>).
/// </summary>
public sealed record LeadSearchEstimateResponse(
    int Objectives,
    int ExaSearches,
    int ApproachA,
    int PagesToCheck,
    decimal ExaUsd,
    decimal TriageUsd,
    decimal ApproachAUsd,
    decimal CheckUsd,
    decimal TotalUsd,
    decimal SearchCapUsd,
    LeadSearchMonthResponse Month,
    decimal MostItCanSpendUsd,
    bool CanStart,
    string? Blocker);

public sealed record LeadMarketResponse(string Code, string Name, IReadOnlyList<string> Languages);

public sealed record LeadSearchSettingsResponse(
    string Description,
    IReadOnlyList<string> Services,
    IReadOnlyList<string> ProjectTypes,
    IReadOnlyList<LeadMarketResponse> Markets,
    IReadOnlyList<string> IdealClients,
    IReadOnlyList<string> Exclusions,
    IReadOnlyList<string> Signals,
    int PagesToCheck,
    DateTime UpdatedAt,
    PersonRefResponse? UpdatedBy,
    bool CanEdit);

public sealed record LeadObjectiveResponse(
    long Id,
    string Code,
    string Market,
    string Language,
    bool Dialect,
    string? City,
    string Category,
    LeadObjectiveWindow Window,
    LeadIntent Intent,
    string Brief,
    IReadOnlyList<string> Queries,
    bool Active,
    bool HighValue,
    bool NeedsReview,
    DateTime? DraftedAt,
    DateTime UpdatedAt);

/// <summary>One of the profile's markets in one of its languages, its active objectives, and whether drafting fills it first.</summary>
public sealed record LeadObjectivePairResponse(string Market, string MarketName, string Language, int Active, bool Gap);

/// <param name="Pairs">Every market and language of the profile, in its order.</param>
public sealed record LeadObjectivesResponse(IReadOnlyList<LeadObjectiveResponse> Items, IReadOnlyList<LeadObjectivePairResponse> Pairs, bool CanEdit);

/// <summary>
/// What a request for drafted objectives would cost, shown before it starts: what one usually costs, the most it can
/// spend, and whether it can start now. <paramref name="Blocker"/> is the error code it would be refused with
/// (<c>lead_search_busy</c>, <c>lead_search_over_cap</c>, <c>research_not_configured</c>).
/// </summary>
public sealed record LeadObjectiveDraftEstimateResponse(
    decimal EstimateUsd,
    decimal MostItCanSpendUsd,
    decimal DraftCapUsd,
    int MaxForPair,
    int MaxForGaps,
    LeadSearchMonthResponse Month,
    bool CanStart,
    string? Blocker);
