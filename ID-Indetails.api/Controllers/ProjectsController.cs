using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Projects;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Files;
using ID_Indetails.api.DTO.Request.Projects;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.Finance;
using ID_Indetails.api.DTO.Response.Projects;
using ID_Indetails.api.RateLimiting;
using ID_Indetails.api.Services.Documents.Abstraction;
using ID_Indetails.api.Services.Projects.Abstraction;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;

namespace ID_Indetails.api.Controllers;

/// <summary>Projects. Projects of a domain the caller can't see read as 404.</summary>
[ApiController]
[Route("api/projects")]
public sealed class ProjectsController(
    IProjectService projectService,
    IProjectStatusService statusService,
    IProjectDeletionService deletion,
    IDocumentService documents) : ControllerBase
{
    [HttpGet]
    [HasPermission(PermissionCodes.ProjectView)]
    public Task<PagedResponse<ProjectSummaryResponse>> List([FromQuery] ProjectListQuery query, CancellationToken cancellationToken)
        => projectService.ListAsync(query, cancellationToken);

    /// <summary>The money of every project the list's filters match (paging aside), for the header above it.</summary>
    [HttpGet("totals")]
    [HasPermission(PermissionCodes.FinancialView)]
    public Task<ProjectListTotalsResponse> Totals([FromQuery] ProjectListQuery query, CancellationToken cancellationToken)
        => projectService.TotalsAsync(query, cancellationToken);

    /// <summary>For the colour picker: the palette, and which of the business's open projects has each colour.</summary>
    [HttpGet("colors")]
    [HasAnyPermission(PermissionCodes.ProjectCreate, PermissionCodes.ProjectEdit)]
    public Task<IReadOnlyList<ProjectColorResponse>> Colors([FromQuery] ProjectColorsQuery query, CancellationToken cancellationToken)
        => projectService.ColorsAsync(query, cancellationToken);

    /// <summary>For the project form: the code a new project would get, and whether the one typed is taken.</summary>
    [HttpGet("next-code")]
    [HasAnyPermission(PermissionCodes.ProjectCreate, PermissionCodes.ProjectEdit)]
    public Task<NextProjectCodeResponse> NextCode([FromQuery] NextProjectCodeQuery query, CancellationToken cancellationToken)
        => projectService.NextCodeAsync(query, cancellationToken);

    /// <summary>Money is included only for callers with financial access.</summary>
    [HttpGet("{projectId:long}")]
    [HasPermission(PermissionCodes.ProjectView)]
    public Task<ProjectResponse> Get(long projectId, CancellationToken cancellationToken)
        => projectService.GetAsync(projectId, cancellationToken);

    /// <summary>A Design project's report as a PDF: internal (everything) or the client summary (no costs, rates, profit or margin).</summary>
    [HttpGet("{projectId:long}/report")]
    [HasPermission(PermissionCodes.FinancialView)]
    [HasPermission(PermissionCodes.WorkEntryViewAll)]
    [EnableRateLimiting(RateLimitPolicies.Export)]
    public async Task<IActionResult> Report(long projectId, [FromQuery] ProjectReportQuery query, CancellationToken cancellationToken)
    {
        var pdf = await documents.ProjectReportPdfAsync(projectId, query, cancellationToken);
        return File(pdf.Content, "application/pdf", pdf.FileName);
    }

    [HttpPost]
    [HasPermission(PermissionCodes.ProjectCreate)]
    public async Task<ActionResult<ProjectResponse>> Create(CreateProjectRequest request, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await projectService.CreateAsync(request, cancellationToken));

    [HttpPut("{projectId:long}")]
    [HasPermission(PermissionCodes.ProjectEdit)]
    public Task<ProjectResponse> Update(long projectId, UpdateProjectRequest request, CancellationToken cancellationToken)
        => projectService.UpdateAsync(projectId, request, cancellationToken);

    /// <summary>Design: client work or internal, and the client.</summary>
    [HttpPut("{projectId:long}/billing")]
    [HasPermission(PermissionCodes.ProjectEdit)]
    [HasPermission(PermissionCodes.FinancialView)]
    public Task<ProjectResponse> UpdateBilling(long projectId, UpdateProjectBillingRequest request, CancellationToken cancellationToken)
        => projectService.UpdateBillingAsync(projectId, request, cancellationToken);

    /// <summary>Design: a client project's customer payment, with why it changes.</summary>
    [HttpPut("{projectId:long}/payment")]
    [HasPermission(PermissionCodes.ProjectEdit)]
    [HasPermission(PermissionCodes.FinancialWrite)]
    public Task<ProjectResponse> UpdatePayment(long projectId, UpdateProjectPaymentRequest request, CancellationToken cancellationToken)
        => projectService.UpdatePaymentAsync(projectId, request, cancellationToken);

    /// <summary>Execution: the employees who oversee the site.</summary>
    [HttpPut("{projectId:long}/staff")]
    [HasPermission(PermissionCodes.ProjectEdit)]
    public Task<ProjectResponse> UpdateStaff(long projectId, UpdateProjectStaffRequest request, CancellationToken cancellationToken)
        => projectService.UpdateStaffAsync(projectId, request, cancellationToken);

    /// <summary>Sets the progress by hand, which requirements then leave alone; null puts it back to following them.</summary>
    [HttpPut("{projectId:long}/progress")]
    [HasPermission(PermissionCodes.ProjectEdit)]
    public Task<ProjectResponse> SetProgress(long projectId, SetProjectProgressRequest request, CancellationToken cancellationToken)
        => statusService.SetProgressAsync(projectId, request, cancellationToken);

    /// <summary>Trades colours with another project of the same business: both change at once.</summary>
    [HttpPost("{projectId:long}/swap-color")]
    [HasPermission(PermissionCodes.ProjectEdit)]
    public Task<ProjectResponse> SwapColor(long projectId, SwapProjectColorRequest request, CancellationToken cancellationToken)
        => projectService.SwapColorAsync(projectId, request, cancellationToken);

    /// <summary>The project's own photo, shown instead of its icon tile, from the caller's upload.</summary>
    [HttpPut("{projectId:long}/photo")]
    [HasPermission(PermissionCodes.ProjectEdit)]
    public Task<ProjectResponse> SetPhoto(long projectId, AttachFileRequest request, CancellationToken cancellationToken)
        => projectService.SetPhotoAsync(projectId, request, cancellationToken);

    [HttpDelete("{projectId:long}/photo")]
    [HasPermission(PermissionCodes.ProjectEdit)]
    public Task<ProjectResponse> RemovePhoto(long projectId, CancellationToken cancellationToken)
        => projectService.RemovePhotoAsync(projectId, cancellationToken);

    /// <summary>Every change of the project's agreed payment, newest first, with why it changed.</summary>
    [HttpGet("{projectId:long}/payment-changes")]
    [HasPermission(PermissionCodes.FinancialView)]
    public Task<IReadOnlyList<ProjectPaymentChangeResponse>> PaymentChanges(long projectId, CancellationToken cancellationToken)
        => projectService.PaymentChangesAsync(projectId, cancellationToken);

    /// <summary>Execution: the supervision rate and TVA. The work price is set by agreeing a BOQ, never here.</summary>
    [HttpPut("{projectId:long}/pricing")]
    [HasPermission(PermissionCodes.ProjectPricingManage)]
    public Task<ProjectResponse> UpdatePricing(long projectId, UpdateProjectPricingRequest request, CancellationToken cancellationToken)
        => projectService.UpdatePricingAsync(projectId, request, cancellationToken);

    [HttpPost("{projectId:long}/hold")]
    [HasPermission(PermissionCodes.ProjectChangeStatus)]
    public Task<ProjectResponse> Hold(long projectId, CancellationToken cancellationToken)
        => statusService.ChangeAsync(projectId, ProjectStatusRules.Action.Hold, cancellationToken);

    [HttpPost("{projectId:long}/resume")]
    [HasPermission(PermissionCodes.ProjectChangeStatus)]
    public Task<ProjectResponse> Resume(long projectId, CancellationToken cancellationToken)
        => statusService.ChangeAsync(projectId, ProjectStatusRules.Action.Resume, cancellationToken);

    /// <summary>
    /// Finalises the project: revenue is locked and open requirements are ticked. <c>{ keepPaidAhead: true }</c> first
    /// raises a client project's price to what the client paid beyond it; <c>{ settleOwed: "excused" }</c> or
    /// <c>"written_off"</c> lowers it to what they paid, so they owe nothing more. The body is optional.
    /// </summary>
    [HttpPost("{projectId:long}/complete")]
    [HasPermission(PermissionCodes.ProjectChangeStatus)]
    public Task<ProjectResponse> Complete(long projectId, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CompleteProjectRequest? request, CancellationToken cancellationToken)
        => statusService.ChangeAsync(projectId, ProjectStatusRules.Action.Complete, cancellationToken, request?.KeepPaidAhead ?? false, request?.SettleOwed);

    /// <summary>What deleting an archived project made by mistake would remove, or why it can't be deleted.</summary>
    [HttpGet("{projectId:long}/deletion")]
    [HasPermission(PermissionCodes.ProjectDelete)]
    public Task<ProjectDeletionResponse> Deletion(long projectId, CancellationToken cancellationToken)
        => deletion.PreviewAsync(projectId, cancellationToken);

    /// <summary>
    /// Deletes an archived project made by mistake, with everything on it: the body names it exactly, as typed. A project
    /// that was invoiced, paid, moved pocket money or supervision, or had hours logged is 422 project_not_deletable.
    /// </summary>
    [HttpDelete("{projectId:long}")]
    [HasPermission(PermissionCodes.ProjectDelete)]
    public async Task<IActionResult> Delete(long projectId, DeleteProjectRequest request, CancellationToken cancellationToken)
    {
        await deletion.DeleteAsync(projectId, request.Title, cancellationToken);
        return NoContent();
    }

    /// <summary>Finalises the project too, unless it was already completed.</summary>
    [HttpPost("{projectId:long}/archive")]
    [HasPermission(PermissionCodes.ProjectChangeStatus)]
    public Task<ProjectResponse> Archive(long projectId, CancellationToken cancellationToken)
        => statusService.ChangeAsync(projectId, ProjectStatusRules.Action.Archive, cancellationToken);

    /// <summary>Unlocks revenue and reopens the requirements that completing ticked.</summary>
    [HttpPost("{projectId:long}/reopen")]
    [HasPermission(PermissionCodes.ProjectChangeStatus)]
    public Task<ProjectResponse> Reopen(long projectId, CancellationToken cancellationToken)
        => statusService.ChangeAsync(projectId, ProjectStatusRules.Action.Reopen, cancellationToken);
}
