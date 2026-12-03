using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// Social media posts. Reading needs any of the area's permissions; writing drafts, sending them for approval and
/// taking them back need <c>social:manage</c>; setting a time, sending a post out, sending it back to its writer,
/// sending failed places again and settling an unknown one need <c>social:publish</c>. See docs/social-media.md,
/// "Posts" and "Approval and scheduling".
/// </summary>
[ApiController]
[Route("api/social/posts")]
public sealed class SocialPostsController(ISocialPostService posts) : ControllerBase
{
    [HttpGet]
    [HasAnyPermission(PermissionCodes.SocialView, PermissionCodes.SocialManage, PermissionCodes.SocialPublish)]
    public Task<SocialPostsResponse> List([FromQuery] SocialPostsQuery query, CancellationToken cancellationToken)
        => posts.ListAsync(query, cancellationToken);

    /// <summary>The accounts a post can go to, what the platforms take, and the kinds of content in use.</summary>
    [HttpGet("options")]
    [HasAnyPermission(PermissionCodes.SocialView, PermissionCodes.SocialManage, PermissionCodes.SocialPublish)]
    public Task<SocialPostOptionsResponse> Options(CancellationToken cancellationToken) => posts.OptionsAsync(cancellationToken);

    [HttpGet("{id:long}")]
    [HasAnyPermission(PermissionCodes.SocialView, PermissionCodes.SocialManage, PermissionCodes.SocialPublish)]
    public Task<SocialPostResponse> Get(long id, CancellationToken cancellationToken) => posts.GetAsync(id, cancellationToken);

    [HttpPost]
    [HasPermission(PermissionCodes.SocialManage)]
    public async Task<ActionResult<SocialPostResponse>> Create(SocialPostRequest request, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await posts.CreateAsync(request, cancellationToken));

    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.SocialManage)]
    public Task<SocialPostResponse> Update(long id, SocialPostRequest request, CancellationToken cancellationToken)
        => posts.UpdateAsync(id, request, cancellationToken);

    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.SocialManage)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken)
    {
        await posts.DeleteAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>Sends a post for approval, with the time its writer would like it to go out, if any.</summary>
    [HttpPost("{id:long}/submit")]
    [HasPermission(PermissionCodes.SocialManage)]
    public Task<SocialPostResponse> Submit(long id, SubmitSocialPostRequest request, CancellationToken cancellationToken)
        => posts.SubmitAsync(id, request, cancellationToken);

    /// <summary>Moves a post that waits for approval, or is scheduled, back to drafts.</summary>
    [HttpPost("{id:long}/withdraw")]
    [HasPermission(PermissionCodes.SocialManage)]
    public Task<SocialPostResponse> Withdraw(long id, CancellationToken cancellationToken) => posts.WithdrawAsync(id, cancellationToken);

    /// <summary>Approves a post to go out at a time, or gives a scheduled one another time.</summary>
    [HttpPost("{id:long}/schedule")]
    [HasPermission(PermissionCodes.SocialPublish)]
    public Task<SocialPostResponse> Schedule(long id, ScheduleSocialPostRequest request, CancellationToken cancellationToken)
        => posts.ScheduleAsync(id, request, cancellationToken);

    /// <summary>Sends a post that waits for approval back to its writer, with a note.</summary>
    [HttpPost("{id:long}/return")]
    [HasPermission(PermissionCodes.SocialPublish)]
    public Task<SocialPostResponse> Return(long id, ReturnSocialPostRequest request, CancellationToken cancellationToken)
        => posts.ReturnAsync(id, request, cancellationToken);

    /// <summary>Sends a post out now, once it passes the checks.</summary>
    [HttpPost("{id:long}/publish")]
    [HasPermission(PermissionCodes.SocialPublish)]
    public Task<SocialPostResponse> PublishNow(long id, CancellationToken cancellationToken) => posts.PublishNowAsync(id, cancellationToken);

    /// <summary>Sends again the places that failed.</summary>
    [HttpPost("{id:long}/retry")]
    [HasPermission(PermissionCodes.SocialPublish)]
    public Task<SocialPostResponse> Retry(long id, CancellationToken cancellationToken) => posts.RetryAsync(id, cancellationToken);

    /// <summary>Says what became of a place nobody could tell had gone out.</summary>
    [HttpPost("{id:long}/targets/{targetId:long}/resolve")]
    [HasPermission(PermissionCodes.SocialPublish)]
    public Task<SocialPostResponse> ResolveTarget(long id, long targetId, ResolveSocialTargetRequest request, CancellationToken cancellationToken)
        => posts.ResolveTargetAsync(id, targetId, request, cancellationToken);
}
