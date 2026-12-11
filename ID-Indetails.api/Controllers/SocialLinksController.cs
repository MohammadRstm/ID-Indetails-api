using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// The links to the company's website that Hourline tags, so a visit can be traced to its platform and campaign.
/// See docs/social-media.md, "Business outcomes".
/// </summary>
[ApiController]
[Route("api/social/links")]
[HasPermission(PermissionCodes.SocialView)]
public sealed class SocialLinksController(ISocialLinksService links) : ControllerBase
{
    /// <summary>The tagged links to one page for a campaign, or for the bio when no campaign is named.</summary>
    [HttpGet]
    public Task<SocialTaggedLinksResponse> Tagged([FromQuery] SocialTaggedLinksQuery query, CancellationToken cancellationToken)
        => links.TaggedAsync(query, cancellationToken);
}
