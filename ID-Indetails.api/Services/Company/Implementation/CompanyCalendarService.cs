using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Company;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Repositories.TimeOff.Abstraction;
using ID_Indetails.api.Repositories.WorkEntries.Abstraction;
using ID_Indetails.api.Services.Auth.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Company.Abstraction;

namespace ID_Indetails.api.Services.Company.Implementation;

/// <summary>
/// Work on projects and sites, and time off, across the company, day by day. An entry counts on the company day it
/// starts, as in Log work; the department is the one it was logged in. Time off counts on each day a granted request took, from its first
/// day, except a holiday, which wins over time off. Sites' hours are there only for a caller who may see them.
/// </summary>
public sealed class CompanyCalendarService(
    ICurrentUser currentUser,
    IPermissionService permissions,
    IWorkEntryRepository entries,
    ITimeOffRepository timeOff,
    IHolidayCalendar holidays,
    IClock clock) : ICompanyCalendarService
{
    public const int MinYear = 2000;

    public async Task<CompanyCalendarYearResponse> YearAsync(int year, CancellationToken cancellationToken = default)
    {
        var maxYear = clock.CompanyToday.Year + 1;
        if (year < MinYear || year > maxYear)
        {
            throw new RequestValidationException(ErrorCodes.ValidationFailed, "year", $"Choose a year from {MinYear} to {maxYear}.");
        }

        var first = new DateOnly(year, 1, 1);
        var last = new DateOnly(year, 12, 31);
        var work = (await entries.RowsAsync(
                new WorkEntrySearch(
                    From: clock.CompanyDayStartUtc(first), To: clock.CompanyDayStartUtc(last.AddDays(1)),
                    Businesses: await BusinessesAsync(cancellationToken)),
                cancellationToken))
            .GroupBy(r => clock.ToCompanyDate(r.StartedAt))
            .ToDictionary(g => g.Key, g => (Minutes: g.Sum(r => r.Minutes), People: g.Select(r => r.UserId).Distinct().Count()));
        var off = (await OffAsync(first, last, cancellationToken))
            .GroupBy(o => o.Day)
            .ToDictionary(g => g.Key, g => g.Select(o => o.UserId).Distinct().Count());

        var days = work.Keys.Union(off.Keys)
            .Order()
            .Select(day => new CompanyCalendarDayTotalResponse(
                day, work.GetValueOrDefault(day).Minutes, work.GetValueOrDefault(day).People, off.GetValueOrDefault(day)))
            .ToList();
        return new CompanyCalendarYearResponse(year, days);
    }

    public async Task<CompanyCalendarDayResponse> DayAsync(DateOnly day, CancellationToken cancellationToken = default)
    {
        var dayEntries = await entries.CalendarEntriesAsync(
            clock.CompanyDayStartUtc(day), clock.CompanyDayStartUtc(day.AddDays(1)), await BusinessesAsync(cancellationToken), cancellationToken);
        var holiday = (await holidays.DaysAsync(cancellationToken)).GetValueOrDefault(day);

        var projects = dayEntries
            .GroupBy(e => e.ProjectId)
            .Select(p => new CompanyCalendarProjectResponse(
                p.Key,
                p.First().ProjectTitle,
                p.First().ProjectCode,
                p.First().ProjectDomain,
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

        var off = await OffAsync(day, day, cancellationToken);
        var people = (await entries.PeopleAsync(off.Select(o => o.UserId).Distinct().ToList(), cancellationToken)).ToDictionary(p => p.Id);
        var away = off
            .Where(o => people.ContainsKey(o.UserId))
            .GroupBy(o => o.UserId)
            .Select(g => new CompanyCalendarTimeOffResponse(g.Key, people[g.Key].Name, people[g.Key].TeamName, g.Any(o => o.Paid)))
            .OrderBy(o => o.Name)
            .ToList();

        return new CompanyCalendarDayResponse(day, holiday, dayEntries.Sum(e => e.Minutes), projects, departments, away);
    }

    /// <summary>Whose work the calendar holds: Design's, and the sites' too for a caller who sees their hours.</summary>
    private async Task<IReadOnlyList<string>> BusinessesAsync(CancellationToken cancellationToken)
        => (await permissions.GetAccessAsync(currentUser.Id, cancellationToken)).SeesHoursOf(DomainCodes.Execution)
            ? DomainCodes.Businesses
            : [DomainCodes.Design];

    /// <summary>Each day from <paramref name="from"/> to <paramref name="to"/> someone took off, but the holidays.</summary>
    private async Task<IReadOnlyList<(DateOnly Day, long UserId, bool Paid)>> OffAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var holidayDays = await holidays.DaysAsync(cancellationToken);
        var days = new List<(DateOnly, long, bool)>();
        foreach (var (userId, period) in await timeOff.GrantedAsync(null, from, to, cancellationToken))
        {
            var start = period.FirstDay > from ? period.FirstDay : from;
            var end = period.LastTaken < to ? period.LastTaken : to;
            for (var day = start; day <= end; day = day.AddDays(1))
            {
                if (!holidayDays.ContainsKey(day))
                {
                    days.Add((day, userId, period.IsPaid == true));
                }
            }
        }

        return days;
    }
}
