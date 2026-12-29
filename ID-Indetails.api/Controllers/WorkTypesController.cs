using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Execution;
using ID_Indetails.api.DTO.Response.Execution;
using ID_Indetails.api.Services.Execution.Abstraction;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>The kinds of work an Execution site may have (HVAC, paint, ...). The Execution admins edit the list in Settings.</summary>
[ApiController]
[Route("api/work-types")]
public sealed class WorkTypesController(IWorkTypeService types) : ControllerBase
{
    /// <summary>The types that can be picked, first to last, for anyone who sees Execution. Archived ones too with <c>includeArchived</c>, for whoever edits the list.</summary>
    [HttpGet]
    [HasPermission(PermissionCodes.ProjectView)]
    public Task<IReadOnlyList<WorkTypeResponse>> List([FromQuery] bool includeArchived, CancellationToken cancellationToken)
        => types.ListAsync(includeArchived, cancellationToken);

    /// <summary>A new type, last in the list (<c>409 work_type_taken</c> when the name is used, whatever its case).</summary>
    [HttpPost]
    [HasPermission(PermissionCodes.SiteProgressManage)]
    public async Task<ActionResult<WorkTypeResponse>> Create(WorkTypeRequest request, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await types.AddAsync(request, cancellationToken));

    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.SiteProgressManage)]
    public Task<WorkTypeResponse> Rename(long id, WorkTypeRequest request, CancellationToken cancellationToken)
        => types.RenameAsync(id, request, cancellationToken);

    /// <summary>Stops the type being picked; sites that already have it keep it.</summary>
    [HttpPost("{id:long}/archive")]
    [HasPermission(PermissionCodes.SiteProgressManage)]
    public Task<WorkTypeResponse> Archive(long id, CancellationToken cancellationToken)
        => types.ArchiveAsync(id, cancellationToken);

    /// <summary>Puts an archived type back, last in the list.</summary>
    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.SiteProgressManage)]
    public Task<WorkTypeResponse> Restore(long id, CancellationToken cancellationToken)
        => types.RestoreAsync(id, cancellationToken);

    /// <summary>Deletes a type no site ever had; any other is archived instead (<c>422 work_type_in_use</c>).</summary>
    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.SiteProgressManage)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken)
    {
        await types.DeleteAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>The new order of the types that can be picked: every one, once (<c>422 work_type_order_stale</c> otherwise).</summary>
    [HttpPut("order")]
    [HasPermission(PermissionCodes.SiteProgressManage)]
    public Task<IReadOnlyList<WorkTypeResponse>> Order(WorkTypeOrderRequest request, CancellationToken cancellationToken)
        => types.OrderAsync(request, cancellationToken);
}
