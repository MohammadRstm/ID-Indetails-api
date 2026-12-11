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
    bool HasNote,
    IReadOnlyList<SocialLeadAnswer> Answers);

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

/// <summary>
/// The posts most worth boosting and the company's mark they were ranked by (docs/social-media.md, "Worth boosting"). A
/// suggestion only: it never holds a budget.
/// </summary>
/// <param name="Since">The client projects that make the mark started or finished from this day.</param>
/// <param name="Projects">Every client project of the span, with a type or not.</param>
/// <param name="ProjectsWithoutType">Projects left out of the mark because they have no type.</param>
/// <param name="FiguresReadAt">When the posts' figures were last read.</param>
public sealed record SocialBoostSuggestionsResponse(
    DateOnly Since,
    int Projects,
    int ProjectsWithoutType,
    int ProjectsWithoutArea,
    int ClientsWithoutCountry,
    IReadOnlyList<SocialMarkTypeResponse> Mark,
    IReadOnlyList<SocialBoostSuggestionResponse> Posts,
    DateTime? FiguresReadAt,
    DateTime PreviewsExpireAt);

/// <param name="Share">Half its share of the typed projects, half its share of their agreed revenue; 0 to 1.</param>
/// <param name="UsualAreaFrom">The middle half of its projects' areas in m², with at least three areas.</param>
/// <param name="Countries">Where its clients live (ISO codes), most clients first.</param>
/// <param name="InMark">At least 15% of the work, or one of the top three types.</param>
public sealed record SocialMarkTypeResponse(
    long TypeId,
    string Name,
    int Projects,
    decimal Share,
    decimal? UsualAreaFrom,
    decimal? UsualAreaTo,
    IReadOnlyList<string> Countries,
    bool InMark);

/// <param name="Score">Out of 100: fit with the mark 50, usual size 10, how it did on its own 35, freshness 5.</param>
/// <param name="Reasons">Why, in words.</param>
/// <param name="Countries">Where clients of its type live, to show the boost there too.</param>
public sealed record SocialBoostSuggestionResponse(
    long PostId,
    long TargetId,
    SocialPlatform Platform,
    SocialPlacement Placement,
    int Score,
    DateOnly PublishedOn,
    string Caption,
    string? ThumbnailUrl,
    string? Permalink,
    long? ProjectId,
    string? ProjectTitle,
    string? TypeName,
    long? Reach,
    long Interactions,
    IReadOnlyList<string> Reasons,
    IReadOnlyList<string> Countries);
