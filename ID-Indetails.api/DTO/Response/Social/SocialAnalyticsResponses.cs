using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Response.Social;

/// <summary>A post's figures as the platform reported them. A figure it didn't give is null.</summary>
/// <param name="Reach">How many different accounts saw it.</param>
/// <param name="Views">How many times it was shown or played.</param>
/// <param name="Interactions">Likes, comments, shares and saves together.</param>
public sealed record SocialFiguresResponse(long? Reach, long? Views, long? Likes, long? Comments, long? Shares, long? Saves, long Interactions);

public sealed record SocialFollowersPointResponse(DateOnly Day, long Followers);

/// <summary>An account over the span: its followers at the end, how they moved, and a point for each day read.</summary>
/// <param name="FollowersChange">The last reading less the first; null with fewer than two readings in the span.</param>
/// <param name="Reach">The account's daily reach added up over the span, when the platform gives it.</param>
public sealed record SocialAccountAnalyticsResponse(
    long AccountId,
    SocialPlatform Platform,
    string Name,
    long? Followers,
    long? FollowersChange,
    long? Reach,
    long? Views,
    IReadOnlyList<SocialFollowersPointResponse> Series);

/// <summary>One place of a post that went out in the span, with its latest figures.</summary>
/// <param name="Day">The company day it went out.</param>
/// <param name="Figures">Null until the figures have been read once.</param>
public sealed record SocialPostAnalyticsRowResponse(
    long PostId,
    long TargetId,
    SocialPlatform Platform,
    SocialPlacement Placement,
    DateTime PublishedAt,
    DateOnly Day,
    string Caption,
    string? Pillar,
    string? ThumbnailUrl,
    string? Permalink,
    SocialFiguresResponse? Figures);

/// <summary>A platform over the span: how many posts went out on it, and their figures added up.</summary>
public sealed record SocialPlatformTotalsResponse(SocialPlatform Platform, int Posts, long Reach, long Views, long Interactions);

/// <summary>How the company's social media did over a span of company days.</summary>
/// <param name="Configured">False until Meta is set up on the server: there are no figures to read.</param>
/// <param name="LastReadAt">When the figures were last read from the platforms; null before the first reading.</param>
/// <param name="Top">The posts people did most with, best first.</param>
public sealed record SocialAnalyticsResponse(
    DateOnly From,
    DateOnly To,
    bool Configured,
    DateTime? LastReadAt,
    IReadOnlyList<SocialAccountAnalyticsResponse> Accounts,
    IReadOnlyList<SocialPlatformTotalsResponse> Totals,
    IReadOnlyList<SocialPostAnalyticsRowResponse> Posts,
    IReadOnlyList<SocialPostAnalyticsRowResponse> Top,
    DateTime LinksExpireAt);

public sealed record SocialFiguresDayResponse(DateOnly Day, SocialFiguresResponse Figures);

/// <summary>One place of a post: where it stands now, and each day's reading since it went out.</summary>
public sealed record SocialTargetAnalyticsResponse(
    long TargetId,
    SocialPlatform Platform,
    SocialPlacement Placement,
    string? Permalink,
    DateTime? PublishedAt,
    SocialFiguresResponse? Latest,
    IReadOnlyList<SocialFiguresDayResponse> History);

public sealed record SocialPostAnalyticsResponse(long PostId, IReadOnlyList<SocialTargetAnalyticsResponse> Targets, DateTime? LastReadAt);

/// <param name="Read">How many accounts and posts were read from the platforms.</param>
public sealed record SocialAnalyticsRefreshResponse(int Read, DateTime? LastReadAt);

/// <summary>Whether a platform gives Hourline one figure, as of the last check.</summary>
/// <param name="Metric">The platform's own name of the figure.</param>
/// <param name="Note">The platform's reason when it refused, or why nothing was asked.</param>
public sealed record SocialMetricCheckResponse(SocialMetricLevel Level, SocialPlatform Platform, string Metric, SocialMetricStatus Status, string? Note);

/// <summary>What the platforms give Hourline, figure by figure.</summary>
/// <param name="CheckedAt">When the platforms were last asked; null before the first check.</param>
public sealed record SocialMetricChecksResponse(bool Configured, DateTime? CheckedAt, IReadOnlyList<SocialMetricCheckResponse> Metrics);
