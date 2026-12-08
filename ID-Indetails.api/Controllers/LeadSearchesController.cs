using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.LeadSearch;
using ID_Indetails.api.DTO.Response.LeadSearch;
using ID_Indetails.api.Services.LeadSearch.Abstraction;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// Lead searches and deeper looks: what they cost and how they ended. Reading needs <c>lead_search:view</c>; starting
/// and cancelling need <c>lead_search:run</c>. See docs/lead-search.md, "Costs".
/// </summary>
[ApiController]
[Route("api/lead-search/searches")]
public sealed class LeadSearchesController(ILeadSearchRunService runs) : ControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.LeadSearchView)]
    public Task<LeadSearchRunsResponse> List([FromQuery] LeadSearchRunsQuery query, CancellationToken cancellationToken)
        => runs.ListAsync(query, cancellationToken);

    [HttpGet("{id:long}")]
    [HasPermission(PermissionCodes.LeadSearchView)]
    public Task<LeadSearchRunDetailResponse> Get(long id, CancellationToken cancellationToken) => runs.GetAsync(id, cancellationToken);

    /// <summary>What a search would cost now, and whether it can start.</summary>
    [HttpGet("estimate")]
    [HasPermission(PermissionCodes.LeadSearchView)]
    public Task<LeadSearchEstimateResponse> Estimate(CancellationToken cancellationToken) => runs.EstimateAsync(cancellationToken);

    /// <summary>Queues a search over the active objectives. It runs in the background.</summary>
    [HttpPost]
    [HasPermission(PermissionCodes.LeadSearchRun)]
    public async Task<ActionResult<LeadSearchRunResponse>> Start(CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await runs.StartAsync(cancellationToken));

    [HttpPost("{id:long}/cancel")]
    [HasPermission(PermissionCodes.LeadSearchRun)]
    public Task<LeadSearchRunResponse> Cancel(long id, CancellationToken cancellationToken) => runs.CancelAsync(id, cancellationToken);
}
