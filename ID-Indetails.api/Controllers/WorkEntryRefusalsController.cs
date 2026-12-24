using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.WorkEntries;
using ID_Indetails.api.DTO.Response.WorkEntries;
using ID_Indetails.api.Services.WorkEntries.Abstraction;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>Refused hours: whoever holds <c>work_entry:refuse</c> refuses part or all of the time someone logged.</summary>
[ApiController]
[Route("api/work-entries/refusals")]
public sealed class WorkEntryRefusalsController(IWorkEntryRefusalService refusals) : ControllerBase
{
    /// <summary>Refused hours between two company days; the caller's own without <c>work_entry:view_all</c>.</summary>
    [HttpGet]
    [HasAnyPermission(PermissionCodes.WorkEntryViewAll, PermissionCodes.WorkEntryViewOwn)]
    public Task<IReadOnlyList<RefusedHoursResponse>> List([FromQuery] RefusalListQuery query, CancellationToken cancellationToken)
        => refusals.ListAsync(query, cancellationToken);

    /// <summary>What refusing these hours would do to the person's day, month and pay. Changes nothing.</summary>
    [HttpPost("preview")]
    [HasPermission(PermissionCodes.WorkEntryRefuse)]
    public Task<RefusalPreviewResponse> Preview(RefusalPreviewRequest request, CancellationToken cancellationToken)
        => refusals.PreviewAsync(request, cancellationToken);

    [HttpPost]
    [HasPermission(PermissionCodes.WorkEntryRefuse)]
    public async Task<ActionResult<IReadOnlyList<RefusedHoursResponse>>> Refuse(RefuseHoursRequest request, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await refusals.RefuseAsync(request, cancellationToken));

    /// <summary>Lets the person log their refused time of a day again.</summary>
    [HttpPost("open")]
    [HasPermission(PermissionCodes.WorkEntryRefuse)]
    public Task<IReadOnlyList<RefusedHoursResponse>> Open(OpenRefusedDayRequest request, CancellationToken cancellationToken)
        => refusals.OpenAsync(request, cancellationToken);

    /// <summary>Undoes a refusal: the time counts again.</summary>
    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.WorkEntryRefuse)]
    public async Task<IActionResult> Undo(long id, CancellationToken cancellationToken)
    {
        await refusals.UndoAsync(id, cancellationToken);
        return NoContent();
    }
}
