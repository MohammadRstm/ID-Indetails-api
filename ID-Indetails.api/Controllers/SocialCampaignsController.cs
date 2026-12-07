using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// Campaigns: a named run of posts about one thing, usually a project. Reading needs any of the area's permissions;
/// writing needs <c>social:manage</c>. See docs/social-media.md, "Campaigns".
/// </summary>
[ApiController]
[Route("api/social")]
public sealed class SocialCampaignsController(ISocialCampaignService campaigns, ISocialNoticeService notices) : ControllerBase
{
    [HttpGet("campaigns")]
    [HasAnyPermission(PermissionCodes.SocialView, PermissionCodes.SocialManage, PermissionCodes.SocialPublish)]
    public Task<SocialCampaignsResponse> List(CancellationToken cancellationToken) => campaigns.ListAsync(cancellationToken);

    [HttpGet("campaigns/{id:long}")]
    [HasAnyPermission(PermissionCodes.SocialView, PermissionCodes.SocialManage, PermissionCodes.SocialPublish)]
    public Task<SocialCampaignResponse> Get(long id, CancellationToken cancellationToken) => campaigns.GetAsync(id, cancellationToken);

    [HttpPost("campaigns")]
    [HasPermission(PermissionCodes.SocialManage)]
    public async Task<ActionResult<SocialCampaignResponse>> Create(SocialCampaignRequest request, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await campaigns.CreateAsync(request, cancellationToken: cancellationToken));

    /// <summary>
    /// A campaign made with up to 12 posts, each given its time at once, with a notice to the area's own admins and the
    /// super admins. It is what Proton does when it is asked to plan and schedule a campaign.
    /// </summary>
    [HttpPost("campaigns/scheduled")]
    [HasPermission(PermissionCodes.SocialManage)]
    public async Task<ActionResult<SocialScheduledCampaignResponse>> CreateScheduled(SocialScheduledCampaignRequest request, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await notices.CreateCampaignAsync(request, cancellationToken: cancellationToken));

    /// <summary>Adds up to 12 posts to a campaign that exists, each given its time at once, with the same notice.</summary>
    [HttpPost("campaigns/{id:long}/scheduled-posts")]
    [HasPermission(PermissionCodes.SocialManage)]
    public async Task<ActionResult<SocialScheduledCampaignResponse>> AddScheduled(long id, SocialScheduledPostsRequest request, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await notices.AddToCampaignAsync(id, request, cancellationToken: cancellationToken));

    /// <summary>Moves every scheduled post of a campaign back to drafts: how a campaign scheduled through Proton is dismissed.</summary>
    [HttpPost("campaigns/{id:long}/withdraw")]
    [HasPermission(PermissionCodes.SocialManage)]
    public Task<SocialWithdrawnResponse> Withdraw(long id, CancellationToken cancellationToken) => notices.WithdrawCampaignAsync(id, cancellationToken);

    [HttpPut("campaigns/{id:long}")]
    [HasPermission(PermissionCodes.SocialManage)]
    public Task<SocialCampaignResponse> Update(long id, SocialCampaignRequest request, CancellationToken cancellationToken)
        => campaigns.UpdateAsync(id, request, cancellationToken);

    /// <summary>Removes a campaign. Its posts stay, as posts of no campaign.</summary>
    [HttpDelete("campaigns/{id:long}")]
    [HasPermission(PermissionCodes.SocialManage)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken)
    {
        await campaigns.DeleteAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>Puts a post in a campaign, or takes it out (<c>campaignId</c> null).</summary>
    [HttpPut("posts/{postId:long}/campaign")]
    [HasPermission(PermissionCodes.SocialManage)]
    public Task<SocialPostResponse> SetPostCampaign(long postId, SetSocialPostCampaignRequest request, CancellationToken cancellationToken)
        => campaigns.SetPostCampaignAsync(postId, request, cancellationToken);

    /// <summary>What could be posted about: website projects with no campaign yet, and the company holidays coming up.</summary>
    [HttpGet("ideas")]
    [HasAnyPermission(PermissionCodes.SocialView, PermissionCodes.SocialManage, PermissionCodes.SocialPublish)]
    public Task<SocialIdeasResponse> Ideas(CancellationToken cancellationToken) => campaigns.IdeasAsync(cancellationToken);
}
