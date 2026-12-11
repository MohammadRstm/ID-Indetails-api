using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// How the company's social media does: the accounts' followers and each post's reach, views and interactions, as
/// the platforms report them. Everything needs <c>social_analytics:view</c>. See docs/social-media.md, "Analytics".
/// </summary>
[ApiController]
[Route("api/social/analytics")]
[HasPermission(PermissionCodes.SocialAnalyticsView)]
public sealed class SocialAnalyticsController(
    ISocialAnalyticsService analytics, ISocialAnalyticsWorkspaceService workspace, ISocialAudienceService audience,
    ISocialPaidMediaService paid, ISocialFindingsService findings, ISocialMetricCheckService checks, ISocialOutcomesService outcomes) : ControllerBase
{
    [HttpGet]
    public Task<SocialAnalyticsResponse> Get([FromQuery] SocialAnalyticsQuery query, CancellationToken cancellationToken)
        => analytics.GetAsync(query, cancellationToken);

    /// <summary>How each account did over a span beside the span before it, and the posts that did best and worst.</summary>
    [HttpGet("overview")]
    public Task<SocialOverviewResponse> Overview([FromQuery] SocialAnalyticsQuery query, CancellationToken cancellationToken)
        => workspace.GetOverviewAsync(query, cancellationToken);

    /// <summary>What kind of content works: formats and pillars compared, and each post against its usual.</summary>
    [HttpGet("content")]
    public Task<SocialContentResponse> ContentPerformance([FromQuery] SocialAnalyticsQuery query, CancellationToken cancellationToken)
        => workspace.GetContentAsync(query, cancellationToken);

    /// <summary>What it led to: each tagged link's posts, website visits, enquiries, clients and (with financial:view) their agreed revenue.</summary>
    [HttpGet("outcomes")]
    public Task<SocialOutcomesResponse> Outcomes([FromQuery] SocialAnalyticsQuery query, CancellationToken cancellationToken)
        => outcomes.GetAsync(query, cancellationToken);

    /// <summary>Who the accounts reach: where they are, their age and gender, and followers against non-followers.</summary>
    [HttpGet("audience")]
    public Task<SocialAudienceResponse> Audience([FromQuery] SocialAnalyticsQuery query, CancellationToken cancellationToken)
        => audience.GetAudienceAsync(query, cancellationToken);

    /// <summary>When the company's posts did well, the windows worth using, and how steadily it posts.</summary>
    [HttpGet("publishing")]
    public Task<SocialPublishingResponse> Publishing([FromQuery] SocialAnalyticsQuery query, CancellationToken cancellationToken)
        => audience.GetPublishingAsync(query, cancellationToken);

    /// <summary>Up to five findings over the span, worked out by rules: what happened, why it matters and what to do.</summary>
    [HttpGet("findings")]
    public Task<SocialFindingsResponse> Findings([FromQuery] SocialAnalyticsQuery query, CancellationToken cancellationToken)
        => findings.GetAsync(query, cancellationToken);

    /// <summary>Which campaigns earned their effort: each content campaign's posts of the span, compared the same way.</summary>
    [HttpGet("campaigns")]
    public Task<SocialCampaignAnalyticsResponse> Campaigns([FromQuery] SocialAnalyticsQuery query, CancellationToken cancellationToken)
        => workspace.GetCampaignsAsync(query, cancellationToken);

    /// <summary>What the ad money bought. Money is for those who run the ads: it also needs <c>social_ads:manage</c>.</summary>
    [HttpGet("paid")]
    [HasPermission(PermissionCodes.SocialAdsManage)]
    public Task<SocialPaidResponse> Paid([FromQuery] SocialAnalyticsQuery query, CancellationToken cancellationToken)
        => paid.GetAsync(query, cancellationToken);

    /// <summary>One post's places that went out, with each day's reading.</summary>
    [HttpGet("posts/{postId:long}")]
    public Task<SocialPostAnalyticsResponse> Post(long postId, CancellationToken cancellationToken)
        => analytics.GetPostAsync(postId, cancellationToken);

    /// <summary>Reads the figures from the platforms now. Refused when they were read a few minutes ago.</summary>
    [HttpPost("refresh")]
    public Task<SocialAnalyticsRefreshResponse> Refresh(CancellationToken cancellationToken) => analytics.RefreshAsync(cancellationToken);

    /// <summary>Which figures the platforms give Hourline, as of the last check.</summary>
    [HttpGet("metric-checks")]
    public Task<SocialMetricChecksResponse> MetricChecks(CancellationToken cancellationToken) => checks.GetAsync(cancellationToken);

    /// <summary>Asks the platforms for one of each figure. It reads only, and is refused when they were asked a few minutes ago.</summary>
    [HttpPost("metric-checks/run")]
    [HasPermission(PermissionCodes.SocialPublish)]
    public Task<SocialMetricChecksResponse> RunMetricChecks(CancellationToken cancellationToken) => checks.RunAsync(cancellationToken);
}
