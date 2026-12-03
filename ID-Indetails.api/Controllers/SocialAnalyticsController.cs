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
public sealed class SocialAnalyticsController(ISocialAnalyticsService analytics) : ControllerBase
{
    [HttpGet]
    public Task<SocialAnalyticsResponse> Get([FromQuery] SocialAnalyticsQuery query, CancellationToken cancellationToken)
        => analytics.GetAsync(query, cancellationToken);

    /// <summary>One post's places that went out, with each day's reading.</summary>
    [HttpGet("posts/{postId:long}")]
    public Task<SocialPostAnalyticsResponse> Post(long postId, CancellationToken cancellationToken)
        => analytics.GetPostAsync(postId, cancellationToken);

    /// <summary>Reads the figures from the platforms now. Refused when they were read a few minutes ago.</summary>
    [HttpPost("refresh")]
    public Task<SocialAnalyticsRefreshResponse> Refresh(CancellationToken cancellationToken) => analytics.RefreshAsync(cancellationToken);
}
