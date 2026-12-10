using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Company;
using ID_Indetails.api.DTO.Response.Company;
using ID_Indetails.api.Services.Company.Abstraction;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>The company-wide kinds of project (villa, apartment, interior, ...) a project may carry. Super admins edit the list in Settings.</summary>
[ApiController]
[Route("api/project-types")]
public sealed class ProjectTypesController(IProjectTypeService types) : ControllerBase
{
    /// <summary>The types that can be picked, first to last. Archived ones too with <c>includeArchived</c>, for super admins.</summary>
    [HttpGet]
    [Authorize]
    public Task<IReadOnlyList<ProjectTypeResponse>> List([FromQuery] bool includeArchived, CancellationToken cancellationToken)
        => types.ListAsync(includeArchived, cancellationToken);

    /// <summary>A new type, last in the list (<c>409 project_type_taken</c> when the name is used, whatever its case).</summary>
    [HttpPost]
    [HasPermission(PermissionCodes.CompanySettingsManage)]
    public async Task<ActionResult<ProjectTypeResponse>> Create(ProjectTypeRequest request, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await types.AddAsync(request, cancellationToken));

    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.CompanySettingsManage)]
    public Task<ProjectTypeResponse> Rename(long id, ProjectTypeRequest request, CancellationToken cancellationToken)
        => types.RenameAsync(id, request, cancellationToken);

    /// <summary>Stops the type being picked; projects that already carry it keep it.</summary>
    [HttpPost("{id:long}/archive")]
    [HasPermission(PermissionCodes.CompanySettingsManage)]
    public Task<ProjectTypeResponse> Archive(long id, CancellationToken cancellationToken)
        => types.ArchiveAsync(id, cancellationToken);

    /// <summary>Puts an archived type back, last in the list.</summary>
    [HttpPost("{id:long}/restore")]
    [HasPermission(PermissionCodes.CompanySettingsManage)]
    public Task<ProjectTypeResponse> Restore(long id, CancellationToken cancellationToken)
        => types.RestoreAsync(id, cancellationToken);

    /// <summary>Deletes a type no project carries; one in use is archived instead (<c>422 project_type_in_use</c>).</summary>
    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.CompanySettingsManage)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken)
    {
        await types.DeleteAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>The new order of the types that can be picked: every one, once (<c>422 project_type_order_stale</c> otherwise).</summary>
    [HttpPut("order")]
    [HasPermission(PermissionCodes.CompanySettingsManage)]
    public Task<IReadOnlyList<ProjectTypeResponse>> Order(ProjectTypeOrderRequest request, CancellationToken cancellationToken)
        => types.OrderAsync(request, cancellationToken);
}
