using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Company;
using ID_Indetails.api.Services.Company.Abstraction;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>The company calendar: Design work across every project, a year at a time and one day in full.</summary>
[ApiController]
[Route("api/company/calendar")]
[HasPermission(PermissionCodes.CompanyView)]
public sealed class CompanyCalendarController(ICompanyCalendarService calendar) : ControllerBase
{
    /// <summary>Each day of <c>year</c> with work: its minutes and how many people logged them.</summary>
    [HttpGet]
    public Task<CompanyCalendarYearResponse> Year([FromQuery] int year, CancellationToken cancellationToken)
        => calendar.YearAsync(year, cancellationToken);

    /// <summary>One day's work by project, person and department, with each entry's times, and the holiday on it if any.</summary>
    [HttpGet("days/{day}")]
    public Task<CompanyCalendarDayResponse> Day(DateOnly day, CancellationToken cancellationToken)
        => calendar.DayAsync(day, cancellationToken);
}
