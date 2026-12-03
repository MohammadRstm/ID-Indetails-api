using ID_Indetails.api.DTO.Response.Company;

namespace ID_Indetails.api.Services.Company.Abstraction;

/// <summary>
/// The company calendar (company:view): Design work across every project, day by day. Execution logs no hours, so it
/// has none here. Holidays come from <c>GET /api/holidays</c>.
/// </summary>
public interface ICompanyCalendarService
{
    /// <summary>Each day of <paramref name="year"/> with work: its minutes and how many people logged them.</summary>
    Task<CompanyCalendarYearResponse> YearAsync(int year, CancellationToken cancellationToken = default);

    /// <summary>One day's work: by project, person and department, with every entry's times.</summary>
    Task<CompanyCalendarDayResponse> DayAsync(DateOnly day, CancellationToken cancellationToken = default);
}
