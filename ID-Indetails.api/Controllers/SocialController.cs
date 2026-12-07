using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// The Social media area: its settings and its connection to Meta. Reading needs any of the area's permissions;
/// changing the settings and checking the connection need <c>social:publish</c>. See docs/social-media.md.
/// </summary>
[ApiController]
[Route("api/social")]
public sealed class SocialController(ISocialSettingsService settings, ISocialConnectionService connection) : ControllerBase
{
    [HttpGet("settings")]
    [HasAnyPermission(PermissionCodes.SocialView, PermissionCodes.SocialManage, PermissionCodes.SocialPublish)]
    public Task<SocialSettingsResponse> Settings(CancellationToken cancellationToken) => settings.GetAsync(cancellationToken);

    [HttpPut("settings")]
    [HasPermission(PermissionCodes.SocialPublish)]
    public Task<SocialSettingsResponse> UpdateSettings(UpdateSocialSettingsRequest request, CancellationToken cancellationToken)
        => settings.UpdateAsync(request, cancellationToken);

    /// <summary>The Facebook Page and Instagram account Hourline publishes to, as of the last check.</summary>
    [HttpGet("connection")]
    [HasAnyPermission(PermissionCodes.SocialView, PermissionCodes.SocialManage, PermissionCodes.SocialPublish)]
    public Task<SocialConnectionResponse> Connection(CancellationToken cancellationToken) => connection.GetAsync(cancellationToken);

    /// <summary>Asks Meta where the connection stands now. Nothing is published.</summary>
    [HttpPost("connection/check")]
    [HasPermission(PermissionCodes.SocialPublish)]
    public Task<SocialConnectionResponse> CheckConnection(CancellationToken cancellationToken) => connection.CheckAsync(cancellationToken);
}
