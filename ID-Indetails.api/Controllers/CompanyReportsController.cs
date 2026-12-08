using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.RateLimiting;
using ID_Indetails.api.Services.Reports.Abstraction;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ID_Indetails.api.Controllers;

/// <summary>The company's reports, to print or keep: the super admins' (company:view and financial:view).</summary>
[ApiController]
[Route("api/company/reports")]
[HasPermission(PermissionCodes.CompanyView)]
[HasPermission(PermissionCodes.FinancialView)]
public sealed class CompanyReportsController(IMonthlyReportService monthly, IAnnualReportService annual) : ControllerBase
{
    /// <summary>The monthly report of the month <c>month</c> starts on (yyyy-MM-01), as a PDF; this month's runs to today.</summary>
    [HttpGet("monthly")]
    [EnableRateLimiting(RateLimitPolicies.Export)]
    public async Task<IActionResult> Monthly([FromQuery] DateOnly month, CancellationToken cancellationToken)
    {
        var pdf = await monthly.PdfAsync(month, cancellationToken);
        return File(pdf.Content, "application/pdf", pdf.FileName);
    }

    /// <summary>The annual report of the calendar year <c>year</c>, as a PDF; this year's runs to today.</summary>
    [HttpGet("annual")]
    [EnableRateLimiting(RateLimitPolicies.Export)]
    public async Task<IActionResult> Annual([FromQuery] int year, CancellationToken cancellationToken)
    {
        var pdf = await annual.PdfAsync(year, cancellationToken);
        return File(pdf.Content, "application/pdf", pdf.FileName);
    }
}
