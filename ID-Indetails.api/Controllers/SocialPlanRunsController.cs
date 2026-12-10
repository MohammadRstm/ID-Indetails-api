using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.RateLimiting;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// "Plan with Proton" on the Calendar: Proton plans and schedules the posts of chosen campaigns across a period, in
/// the background, and the posts wait for approval as ever. Needs <c>social:publish</c>, <c>social:manage</c> (Proton
/// schedules with the drafting tools) and <c>proton:use</c>; money
/// shows only to <c>proton_budget:manage</c>. See docs/social-media.md, "Planning with Proton".
/// </summary>
[ApiController]
[Route("api/social/plan-runs")]
[HasPermission(PermissionCodes.SocialPublish)]
[HasPermission(PermissionCodes.SocialManage)]
[HasPermission(PermissionCodes.ProtonUse)]
public sealed class SocialPlanRunsController(ISocialPlanRunService runs) : ControllerBase
{
    /// <summary>What a run would take: a Proton question per campaign, the caller's questions left, and the cost for those who see it.</summary>
    [HttpGet("estimate")]
    public Task<SocialPlanEstimateResponse> Estimate([FromQuery] SocialPlanEstimateQuery query, CancellationToken cancellationToken)
        => runs.EstimateAsync(query, cancellationToken);

    /// <summary>Starts a run. One at a time for the company: <c>409 social_plan_busy</c> while one is queued or running.</summary>
    [HttpPost]
    [EnableRateLimiting(RateLimitPolicies.Proton)]
    public async Task<ActionResult<SocialPlanRunResponse>> Start(StartSocialPlanRunRequest request, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await runs.StartAsync(request, cancellationToken));

    /// <summary>The run going on, or the latest one for 12 hours after it ended; <c>204</c> when there is none.</summary>
    [HttpGet("current")]
    public async Task<ActionResult<SocialPlanRunResponse>> Current(CancellationToken cancellationToken)
        => await runs.CurrentAsync(cancellationToken) is { } run ? run : NoContent();

    [HttpGet("{id:long}")]
    public Task<SocialPlanRunResponse> Get(long id, CancellationToken cancellationToken) => runs.GetAsync(id, cancellationToken);

    /// <summary>Stops a run: the campaign being planned is cancelled and the rest skipped. Posts already scheduled stay.</summary>
    [HttpPost("{id:long}/stop")]
    public Task<SocialPlanRunResponse> Stop(long id, CancellationToken cancellationToken) => runs.StopAsync(id, cancellationToken);
}
