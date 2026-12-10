using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Response.Social;

/// <summary>A period's ad spend and results with every campaign. Money is in the ad account's currency.</summary>
/// <param name="Connected">Whether ads are switched on with an ad account; the figures already read show either way.</param>
public sealed record SocialAdsResponse(
    DateOnly From,
    DateOnly To,
    bool Connected,
    DateTime? LastReadAt,
    SocialAdTotalsResponse Totals,
    IReadOnlyList<SocialAdRowResponse> Campaigns,
    SocialAdCapsResponse Caps);

/// <summary>The period's totals. Reach adds each day's reach, so someone reached on two days counts twice.</summary>
public sealed record SocialAdTotalsResponse(
    string? Currency,
    decimal Spend,
    long Reach,
    long Impressions,
    long Clicks,
    long Messages,
    long Leads,
    decimal? CostPerMessage,
    decimal? CostPerLead);

/// <summary>One campaign, with what it spent and brought in the period.</summary>
public sealed record SocialAdRowResponse(
    long Id,
    string Name,
    SocialAdGoal Goal,
    SocialAdStatus Status,
    bool FromHourline,
    string Currency,
    decimal? DailyBudget,
    decimal? TotalBudget,
    DateTime? StartsAt,
    DateTime? EndsAt,
    long? PostId,
    SocialPlatform? Platform,
    SocialPlacement? Placement,
    string? Permalink,
    bool Facebook,
    bool Instagram,
    decimal Spend,
    long Reach,
    long Impressions,
    long Clicks,
    long Messages,
    long Leads,
    bool CanPause,
    bool CanResume,
    bool CanStop,
    bool CanRetry,
    string? ErrorMessage);

public sealed record SocialAdDayResponse(DateOnly Day, decimal Spend, long? Reach, long? Impressions, long? Clicks, long? Messages, long? Leads);

/// <summary>One campaign in full: its audience and its days since it started.</summary>
public sealed record SocialAdResponse(
    SocialAdRowResponse Campaign,
    SocialAdAudience? Audience,
    bool Housing,
    SocialAdChat? Chat,
    string? LeadFormName,
    string? MetaStatus,
    IReadOnlyList<SocialAdDayResponse> Days,
    DateTime? LastReadAt);

/// <param name="PlannedThisMonth">What the boosts started this month plan to spend.</param>
/// <param name="SpentThisMonth">What every campaign spent this month, as last read.</param>
public sealed record SocialAdCapsResponse(
    decimal? PerBoost,
    decimal? PerMonth,
    decimal PlannedThisMonth,
    decimal SpentThisMonth,
    string? Currency,
    decimal MinDailyBudget,
    int MaxDays);

public sealed record SocialAdTargetingOptionResponse(string Key, string Name, SocialAdPlaceKind? PlaceKind, string? CountryCode);

public sealed record SocialLeadFormResponse(string Id, string Name, bool Active);

public sealed record SocialAdsRefreshResponse(int Read, DateTime? LastReadAt);

public sealed record SocialLeadRowResponse(
    long Id,
    string? FullName,
    string? Phone,
    string? Email,
    string? FormName,
    long? CampaignId,
    string? CampaignName,
    DateTime SentAt,
    SocialLeadStatus Status,
    long? ClientId,
    bool HasNote);

public sealed record SocialLeadsResponse(IReadOnlyList<SocialLeadRowResponse> Items, int Page, int PageSize, int TotalCount, int NewCount);

public sealed record SocialLeadResponse(
    long Id,
    string? FullName,
    string? Phone,
    string? Email,
    string? FormName,
    long? CampaignId,
    string? CampaignName,
    DateTime SentAt,
    DateTime ReceivedAt,
    SocialLeadStatus Status,
    string? Note,
    string? HandledByName,
    DateTime? HandledAt,
    long? ClientId,
    IReadOnlyList<SocialLeadAnswer> Answers);
