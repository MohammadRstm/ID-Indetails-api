using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Response.Social;

/// <summary>What a run would take: one Proton question per campaign.</summary>
/// <param name="QuestionsLeft">The caller's Proton questions left this month.</param>
/// <param name="Usd">The expected cost; null unless the caller sees Proton's money (<c>proton_budget:manage</c>).</param>
/// <param name="BasedOnRuns">How many planned campaigns the estimate rests on; 0 for the fallback figure.</param>
public sealed record SocialPlanEstimateResponse(int Campaigns, int Questions, int QuestionsLeft, decimal? Usd, int BasedOnRuns);

/// <summary>A "Plan with Proton" run and its campaigns.</summary>
/// <param name="From">The period's first day.</param>
/// <param name="To">The period's last day.</param>
/// <param name="PostsScheduled">Every campaign's together.</param>
/// <param name="Usd">What it cost so far; null unless the caller sees Proton's money (<c>proton_budget:manage</c>).</param>
public sealed record SocialPlanRunResponse(
    long Id,
    SocialPlanRunStatus Status,
    DateOnly From,
    DateOnly To,
    PersonRefResponse StartedBy,
    DateTime CreatedAt,
    DateTime? StartedAt,
    DateTime? FinishedAt,
    int PostsScheduled,
    decimal? Usd,
    IReadOnlyList<SocialPlanRunCampaignResponse> Campaigns);

/// <param name="Error">Why it failed or was skipped.</param>
/// <param name="Summary">What Proton said it planned.</param>
public sealed record SocialPlanRunCampaignResponse(
    long CampaignId,
    string Name,
    SocialPlanCampaignStatus Status,
    int PostsScheduled,
    string? Error,
    string? Summary);
