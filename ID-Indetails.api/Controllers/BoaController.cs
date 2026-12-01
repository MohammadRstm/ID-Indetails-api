using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Boa;
using ID_Indetails.api.DTO.Response.Boa;
using ID_Indetails.api.RateLimiting;
using ID_Indetails.api.Services.Boa.Abstraction;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// A Design project's BOA, kept by holders of <c>boa:manage</c> (super admins by default): its rows, and its download as
/// PDF or Excel. A project of a business the caller can't see reads as 404; an Execution site is refused.
/// </summary>
[ApiController]
[Route("api/projects/{projectId:long}/boa")]
[HasPermission(PermissionCodes.BoaManage)]
public sealed class BoaController(IBoaService boa) : ControllerBase
{
    [HttpGet]
    public Task<BoaResponse> List(long projectId, CancellationToken cancellationToken)
        => boa.ListAsync(projectId, cancellationToken);

    [HttpPost]
    public async Task<ActionResult<BoaEntryResponse>> Add(long projectId, SaveBoaEntryRequest request, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await boa.AddAsync(projectId, request, cancellationToken));

    /// <summary>Replaces the row: its day and every text.</summary>
    [HttpPut("{entryId:long}")]
    public Task<BoaEntryResponse> Update(long projectId, long entryId, SaveBoaEntryRequest request, CancellationToken cancellationToken)
        => boa.UpdateAsync(projectId, entryId, request, cancellationToken);

    [HttpDelete("{entryId:long}")]
    public async Task<IActionResult> Delete(long projectId, long entryId, CancellationToken cancellationToken)
    {
        await boa.DeleteAsync(projectId, entryId, cancellationToken);
        return NoContent();
    }

    /// <summary>The BOA for the client, as a PDF; <c>from</c> and <c>to</c> narrow the days.</summary>
    [HttpGet("pdf")]
    [EnableRateLimiting(RateLimitPolicies.Export)]
    public async Task<IActionResult> Pdf(long projectId, [FromQuery] BoaExportQuery query, CancellationToken cancellationToken)
    {
        var file = await boa.PdfAsync(projectId, query, cancellationToken);
        return File(file.Content, file.ContentType, file.FileName);
    }

    /// <summary>The same rows as an Excel workbook (.xlsx).</summary>
    [HttpGet("xlsx")]
    [EnableRateLimiting(RateLimitPolicies.Export)]
    public async Task<IActionResult> Excel(long projectId, [FromQuery] BoaExportQuery query, CancellationToken cancellationToken)
    {
        var file = await boa.ExcelAsync(projectId, query, cancellationToken);
        return File(file.Content, file.ContentType, file.FileName);
    }
}
