using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Company;
using ID_Indetails.api.DTO.Response.Company;
using ID_Indetails.api.Services.Company.Abstraction;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// Company holidays: paid days off with nothing to log. Every staff member reads them; holders of
/// <c>working_time:manage</c> (super admins) set them on the company overview.
/// </summary>
[ApiController]
[Route("api/holidays")]
public sealed class HolidaysController(IHolidayService holidays) : ControllerBase
{
    /// <summary>The holidays with a day in <c>year</c> (this year by default), first day first.</summary>
    [HttpGet]
    [Authorize]
    public Task<IReadOnlyList<HolidayResponse>> List([FromQuery] int? year, CancellationToken cancellationToken)
        => holidays.ListAsync(year, cancellationToken);

    /// <summary>How many people already logged hours on these days: a holiday there turns those hours into overtime.</summary>
    [HttpGet("hours")]
    [HasPermission(PermissionCodes.WorkingTimeManage)]
    public Task<HolidayHoursResponse> Hours([FromQuery] DateOnly[] days, CancellationToken cancellationToken)
        => holidays.HoursAsync(days, cancellationToken);

    /// <summary>A new holiday (<c>422 holiday_day_taken</c> when another holiday covers one of its days).</summary>
    [HttpPost]
    [HasPermission(PermissionCodes.WorkingTimeManage)]
    public async Task<ActionResult<HolidayResponse>> Create(SaveHolidayRequest request, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await holidays.AddAsync(request, cancellationToken));

    /// <summary>Renames a holiday or changes its days, past ones included: pay follows at once.</summary>
    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.WorkingTimeManage)]
    public Task<HolidayResponse> Update(long id, SaveHolidayRequest request, CancellationToken cancellationToken)
        => holidays.UpdateAsync(id, request, cancellationToken);

    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.WorkingTimeManage)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken)
    {
        await holidays.DeleteAsync(id, cancellationToken);
        return NoContent();
    }
}
