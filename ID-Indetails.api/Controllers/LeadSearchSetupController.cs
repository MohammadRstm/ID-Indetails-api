using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.LeadSearch;
using ID_Indetails.api.DTO.Response.LeadSearch;
using ID_Indetails.api.Services.LeadSearch.Abstraction;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// Lead Search's setup: the profile every search is given, and the objectives. Reading needs <c>lead_search:view</c>;
/// changing needs <c>lead_search:run</c>. Objectives are switched off, never deleted, except a draft that was never switched
/// on. Claude drafts objectives on request, for a cost. See docs/lead-search.md, "Setup" and "Drafting objectives".
/// </summary>
[ApiController]
[Route("api/lead-search")]
public sealed class LeadSearchSetupController(ILeadSearchSetupService setup) : ControllerBase
{
    [HttpGet("settings")]
    [HasPermission(PermissionCodes.LeadSearchView)]
    public Task<LeadSearchSettingsResponse> GetSettings(CancellationToken cancellationToken) => setup.GetSettingsAsync(cancellationToken);

    [HttpPut("settings")]
    [HasPermission(PermissionCodes.LeadSearchRun)]
    public Task<LeadSearchSettingsResponse> UpdateSettings(UpdateLeadSearchSettingsRequest request, CancellationToken cancellationToken)
        => setup.UpdateSettingsAsync(request, cancellationToken);

    [HttpGet("objectives")]
    [HasPermission(PermissionCodes.LeadSearchView)]
    public Task<LeadObjectivesResponse> ListObjectives(CancellationToken cancellationToken) => setup.ListObjectivesAsync(cancellationToken);

    [HttpPost("objectives")]
    [HasPermission(PermissionCodes.LeadSearchRun)]
    public async Task<ActionResult<LeadObjectiveResponse>> CreateObjective(LeadObjectiveRequest request, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await setup.CreateObjectiveAsync(request, cancellationToken));

    [HttpPut("objectives/{id:long}")]
    [HasPermission(PermissionCodes.LeadSearchRun)]
    public Task<LeadObjectiveResponse> UpdateObjective(long id, LeadObjectiveRequest request, CancellationToken cancellationToken)
        => setup.UpdateObjectiveAsync(id, request, cancellationToken);

    /// <summary>Discards a draft that was never switched on.</summary>
    [HttpDelete("objectives/{id:long}")]
    [HasPermission(PermissionCodes.LeadSearchRun)]
    public async Task<IActionResult> DeleteObjective(long id, CancellationToken cancellationToken)
    {
        await setup.DeleteObjectiveAsync(id, cancellationToken);
        return NoContent();
    }

    [HttpGet("objectives/drafts/estimate")]
    [HasPermission(PermissionCodes.LeadSearchView)]
    public Task<LeadObjectiveDraftEstimateResponse> DraftEstimate(CancellationToken cancellationToken)
        => setup.DraftEstimateAsync(cancellationToken);

    /// <summary>Queues a drafting run; its drafts are added switched off, for review.</summary>
    [HttpPost("objectives/drafts")]
    [HasPermission(PermissionCodes.LeadSearchRun)]
    public async Task<ActionResult<LeadSearchRunResponse>> DraftObjectives(DraftLeadObjectivesRequest request, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await setup.DraftObjectivesAsync(request, cancellationToken));
}
