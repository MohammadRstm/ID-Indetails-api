using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Company;
using ID_Indetails.api.DTO.Response.Company;
using ID_Indetails.api.Services.Company.Abstraction;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// The company's cash book on Settings › Finance: the year's opening balance and the money put in or taken out by hand.
/// Reading takes company:view and financial:view (the super admins'); changing it also takes financial:write.
/// </summary>
[ApiController]
[Route("api/company/cash")]
[HasPermission(PermissionCodes.CompanyView)]
[HasPermission(PermissionCodes.FinancialView)]
public sealed class CompanyCashController(ICompanyCashService cash) : ControllerBase
{
    [HttpGet("{year:int}")]
    public Task<CompanyCashYearResponse> Year(int year, CancellationToken cancellationToken)
        => cash.YearAsync(year, cancellationToken);

    [HttpPut("{year:int}/opening")]
    [HasPermission(PermissionCodes.FinancialWrite)]
    public Task<CompanyCashYearResponse> SetOpening(int year, SetCashOpeningRequest request, CancellationToken cancellationToken)
        => cash.SetOpeningAsync(year, request, cancellationToken);

    [HttpPost("adjustments")]
    [HasPermission(PermissionCodes.FinancialWrite)]
    public async Task<ActionResult<CompanyCashYearResponse>> AddAdjustment(AddCashAdjustmentRequest request, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await cash.AddAdjustmentAsync(request, cancellationToken));

    [HttpDelete("adjustments/{id:long}")]
    [HasPermission(PermissionCodes.FinancialWrite)]
    public async Task<IActionResult> RemoveAdjustment(long id, CancellationToken cancellationToken)
    {
        await cash.RemoveAdjustmentAsync(id, cancellationToken);
        return NoContent();
    }
}
