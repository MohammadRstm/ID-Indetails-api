using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Company;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Repositories.WorkEntries.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Company.Abstraction;

namespace ID_Indetails.api.Services.Company.Implementation;

/// <summary>
/// Design work across the company, day by day. An entry counts on the company day it starts, as in Log work; the
/// department is the one it was logged in.
/// </summary>
public sealed class CompanyCalendarService(IWorkEntryRepository entries, IHolidayCalendar holidays, IClock clock) : ICompanyCalendarService
{
    public const int MinYear = 2000;

    public async Task<CompanyCalendarYearResponse> YearAsync(int year, CancellationToken cancellationToken = default)
    {
        var maxYear = clock.CompanyToday.Year + 1;
        if (year < MinYear || year > maxYear)
        {
            throw new RequestValidationException(ErrorCodes.ValidationFailed, "year", $"Choose a year from {MinYear} to {maxYear}.");
        }

        var rows = await entries.RowsAsync(
            new WorkEntrySearch(From: clock.CompanyDayStartUtc(new DateOnly(year, 1, 1)), To: clock.CompanyDayStartUtc(new DateOnly(year + 1, 1, 1))),
            cancellationToken);
        var days = rows
            .GroupBy(r => clock.ToCompanyDate(r.StartedAt))
            .OrderBy(g => g.Key)
            .Select(g => new CompanyCalendarDayTotalResponse(g.Key, g.Sum(r => r.Minutes), g.Select(r => r.UserId).Distinct().Count()))
            .ToList();
        return new CompanyCalendarYearResponse(year, days);
    }

    public async Task<CompanyCalendarDayResponse> DayAsync(DateOnly day, CancellationToken cancellationToken = default)
    {
        var dayEntries = await entries.CalendarEntriesAsync(clock.CompanyDayStartUtc(day), clock.CompanyDayStartUtc(day.AddDays(1)), cancellationToken);
        var holiday = (await holidays.DaysAsync(cancellationToken)).GetValueOrDefault(day);

        var projects = dayEntries
            .GroupBy(e => e.ProjectId)
            .Select(p => new CompanyCalendarProjectResponse(
                p.Key,
                p.First().ProjectTitle,
                p.First().ProjectCode,
                p.First().ProjectTint,
                p.Sum(e => e.Minutes),
                p.GroupBy(e => (e.UserId, e.Department))
                    .Select(person => new CompanyCalendarPersonResponse(
                        person.Key.UserId,
                        person.First().UserName,
                        person.Key.Department,
                        person.Sum(e => e.Minutes),
                        person.Select(e => new CompanyCalendarEntryResponse(e.Id, e.StartedAt, e.EndedAt, e.Minutes, e.Description)).ToList()))
                    .OrderByDescending(person => person.Minutes).ThenBy(person => person.Name)
                    .ToList()))
            .OrderByDescending(p => p.Minutes).ThenBy(p => p.Title)
            .ToList();

        var departments = dayEntries
            .GroupBy(e => e.Department)
            .Select(d => new CompanyCalendarDepartmentResponse(d.Key, d.Sum(e => e.Minutes), d.Select(e => e.UserId).Distinct().Count()))
            .OrderBy(d => d.Name is null).ThenByDescending(d => d.Minutes).ThenBy(d => d.Name)
            .ToList();

        return new CompanyCalendarDayResponse(day, holiday, dayEntries.Sum(e => e.Minutes), projects, departments);
    }
}
