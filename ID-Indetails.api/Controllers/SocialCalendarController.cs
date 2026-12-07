using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// The Social media calendar: the posts of a span of days, and the Instagram grid as it will look. Read-only, for
/// anyone with one of the area's permissions. See docs/social-media.md, "The calendar".
/// </summary>
[ApiController]
[Route("api/social/calendar")]
[HasAnyPermission(PermissionCodes.SocialView, PermissionCodes.SocialManage, PermissionCodes.SocialPublish)]
public sealed class SocialCalendarController(ISocialCalendarService calendar) : ControllerBase
{
    [HttpGet]
    public Task<SocialCalendarResponse> Get([FromQuery] SocialCalendarQuery query, CancellationToken cancellationToken)
        => calendar.GetAsync(query, cancellationToken);

    /// <summary>The Instagram profile as it will look: what is still to come, then what is out.</summary>
    [HttpGet("grid")]
    public Task<SocialGridResponse> Grid(CancellationToken cancellationToken) => calendar.GridAsync(cancellationToken);
}
