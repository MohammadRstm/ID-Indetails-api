using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Repositories.Social.Abstraction;

namespace ID_Indetails.api.Services.Social.Abstraction;

/// <summary>How the company's social media did, from the figures read into Hourline (docs/social-media.md, "Analytics").</summary>
public interface ISocialAnalyticsService
{
    /// <summary>A span of company days: the accounts' followers, the posts that went out and their figures.</summary>
    Task<SocialAnalyticsResponse> GetAsync(SocialAnalyticsQuery query, CancellationToken cancellationToken = default);

    /// <summary>One post's places that went out, each with where it stands now and each day's reading.</summary>
    Task<SocialPostAnalyticsResponse> GetPostAsync(long postId, CancellationToken cancellationToken = default);

    /// <summary>Reads the figures from the platforms now, unless they were read a few minutes ago.</summary>
    Task<SocialAnalyticsRefreshResponse> RefreshAsync(CancellationToken cancellationToken = default);
}

/// <summary>The Overview's findings, read by the page and by Proton alike.</summary>
public interface ISocialFindingsService
{
    /// <summary>Up to five findings over a span, by the rules in <c>SocialFindingRules</c>.</summary>
    Task<SocialFindingsResponse> GetAsync(SocialAnalyticsQuery query, CancellationToken cancellationToken = default);
}

/// <summary>The Paid media tab of the Analytics workspace, from the ad account's stored days.</summary>
public interface ISocialPaidMediaService
{
    /// <summary>What the ad money bought over a span, beside the span before.</summary>
    Task<SocialPaidResponse> GetAsync(SocialAnalyticsQuery query, CancellationToken cancellationToken = default);
}

/// <summary>The Audience and Publishing tabs of the Analytics workspace, worked out from the stored figures.</summary>
public interface ISocialAudienceService
{
    /// <summary>Who each account reaches: its latest snapshot, and followers against non-followers over the span.</summary>
    Task<SocialAudienceResponse> GetAudienceAsync(SocialAnalyticsQuery query, CancellationToken cancellationToken = default);

    /// <summary>When the company's posts did well and how steadily it posts.</summary>
    Task<SocialPublishingResponse> GetPublishingAsync(SocialAnalyticsQuery query, CancellationToken cancellationToken = default);
}

/// <summary>
/// The Analytics workspace's tabs, worked out from the stored figures (docs/social-media.md, "Reading the figures").
/// Nothing here asks a platform.
/// </summary>
public interface ISocialAnalyticsWorkspaceService
{
    /// <summary>How each account did over a span beside the span before it, and the posts that did best and worst.</summary>
    Task<SocialOverviewResponse> GetOverviewAsync(SocialAnalyticsQuery query, CancellationToken cancellationToken = default);

    /// <summary>What kind of content works: formats and pillars compared, and each post against its usual.</summary>
    Task<SocialContentResponse> GetContentAsync(SocialAnalyticsQuery query, CancellationToken cancellationToken = default);

    /// <summary>Which campaigns earned their effort: each campaign's posts of the span, compared the same way.</summary>
    Task<SocialCampaignAnalyticsResponse> GetCampaignsAsync(SocialAnalyticsQuery query, CancellationToken cancellationToken = default);

    /// <summary>
    /// The posts others are compared with, as of now, and each item of the places asked for (by place), so a single
    /// post can be set against its usual.
    /// </summary>
    Task<(SocialPeers Peers, IReadOnlyDictionary<long, SocialItemHistory> ByTarget)> PeersAsync(CancellationToken cancellationToken = default);
}

/// <summary>Reads the platforms' figures into Hourline. Run by <c>SocialInsightsJob</c> once a day, and by a refresh.</summary>
public interface ISocialInsightsReader
{
    /// <summary>Reads each connected account and each recently published place of a post. Returns how many were read.</summary>
    Task<int> ReadAsync(CancellationToken cancellationToken = default);
}

/// <summary>What the platforms give Hourline, figure by figure (docs/social-media.md, "What the platforms give").</summary>
public interface ISocialMetricCheckService
{
    /// <summary>The last check's findings. Never asks a platform.</summary>
    Task<SocialMetricChecksResponse> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>Asks the platforms for one of each figure and keeps what they did. Reads only.</summary>
    Task<SocialMetricChecksResponse> RunAsync(CancellationToken cancellationToken = default);
}
