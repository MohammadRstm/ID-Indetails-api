using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// The messages sent through the public website's contact form, with the link each visitor arrived by. Personal
/// data: everything needs <c>social_enquiries:view</c>. See docs/social-media.md, "Enquiries".
/// </summary>
[ApiController]
[Route("api/social/enquiries")]
[HasPermission(PermissionCodes.SocialEnquiriesView)]
public sealed class SocialEnquiriesController(ISocialEnquiriesService enquiries) : ControllerBase
{
    [HttpGet]
    public Task<SocialEnquiriesResponse> List([FromQuery] SocialEnquiriesQuery query, CancellationToken cancellationToken)
        => enquiries.ListAsync(query, cancellationToken);

    [HttpGet("{id:long}")]
    public Task<SocialEnquiryResponse> Get(long id, CancellationToken cancellationToken) => enquiries.GetAsync(id, cancellationToken);

    [HttpPatch("{id:long}")]
    public Task<SocialEnquiryResponse> Update(long id, [FromBody] UpdateSocialEnquiryRequest request, CancellationToken cancellationToken)
        => enquiries.UpdateAsync(id, request, cancellationToken);
}
