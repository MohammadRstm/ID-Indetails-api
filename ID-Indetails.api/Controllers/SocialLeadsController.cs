using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// The people who filled in the company's ad forms. Personal data: everything needs <c>social_leads:view</c>, which
/// only super admins hold by default. See docs/social-media.md, "Leads".
/// </summary>
[ApiController]
[Route("api/social/leads")]
[HasPermission(PermissionCodes.SocialLeadsView)]
public sealed class SocialLeadsController(ISocialLeadsService leads) : ControllerBase
{
    [HttpGet]
    public Task<SocialLeadsResponse> List([FromQuery] SocialLeadsQuery query, CancellationToken cancellationToken)
        => leads.ListAsync(query, cancellationToken);

    [HttpGet("{id:long}")]
    public Task<SocialLeadResponse> Get(long id, CancellationToken cancellationToken) => leads.GetAsync(id, cancellationToken);

    /// <summary>Marks how a lead was handled, and links the client it became.</summary>
    [HttpPatch("{id:long}")]
    public Task<SocialLeadResponse> Update(long id, [FromBody] UpdateSocialLeadRequest request, CancellationToken cancellationToken)
        => leads.UpdateAsync(id, request, cancellationToken);
}
