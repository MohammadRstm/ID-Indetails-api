using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.LeadSearch;
using ID_Indetails.api.DTO.Response.LeadSearch;
using ID_Indetails.api.Services.LeadSearch.Abstraction;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// The leads Lead Search found. Reading needs <c>lead_search:view</c>; shortlisting, dismissing, notes and a deeper look
/// need <c>lead_search:run</c>. See docs/lead-search.md, "Leads".
/// </summary>
[ApiController]
[Route("api/lead-search/leads")]
public sealed class LeadsController(ILeadService leads) : ControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.LeadSearchView)]
    public Task<LeadsResponse> List([FromQuery] LeadsQuery query, CancellationToken cancellationToken)
        => leads.ListAsync(query, cancellationToken);

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.LeadSearchView)]
    public Task<LeadResponse> Get(long id, CancellationToken cancellationToken) => leads.GetAsync(id, cancellationToken);

    [HttpPatch("{id:long}")]
    [HasPermission(PermissionCodes.LeadSearchRun)]
    public Task<LeadResponse> Update(long id, UpdateLeadRequest request, CancellationToken cancellationToken)
        => leads.UpdateAsync(id, request, cancellationToken);

    /// <summary>Queues a deeper look at a lead that matches no existing client. It runs in the background.</summary>
    [HttpPost("{id:long}/deeper-look")]
    [HasPermission(PermissionCodes.LeadSearchRun)]
    public async Task<ActionResult<LeadSearchRunResponse>> DeeperLook(long id, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await leads.StartDeeperLookAsync(id, cancellationToken));
}
