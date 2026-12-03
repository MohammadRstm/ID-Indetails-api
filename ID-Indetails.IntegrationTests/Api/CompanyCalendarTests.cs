using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Company;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// The company calendar (3 December 2026): Design work across the company, a year at a time and one day in full. The
/// work is written straight to the database in June 2005, which no other test logs in.
/// </summary>
public class CompanyCalendarTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;
    private ProjectTestSteps Projects => new(_steps);

    private async Task<T> OkAsync<T>(Task<HttpResponseMessage> call)
    {
        var response = await call;
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<T>();
    }

    private Task InsertAsync(long userId, long projectId, long? teamId, string startUtc, string endUtc, string description)
        => _steps.ExecuteAsync(
            "INSERT INTO work_entries (user_id, project_id, team_id, description, started_at, ended_at, created_at) " +
            "VALUES (@u, @p, @t, @d, @s, @e, UTC_TIMESTAMP(3))",
            ("@u", userId), ("@p", projectId), ("@t", (object?)teamId ?? DBNull.Value), ("@d", description), ("@s", startUtc), ("@e", endUtc));

    [Fact]
    public async Task The_calendar_shows_each_days_hours_and_time_off_and_who_logged_them_on_which_project_in_which_department()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, designer) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var team = await _steps.CreateTeamAsync(superAdmin, DomainCodes.Design, "Interior");
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);

        // Beirut is UTC+3 in June: 09:00 to 11:00 and 13:00 to 13:30 on the 14th, then an hour on the 15th by someone
        // with no department
        await InsertAsync(designer.User.Id, project.Id, team.Id, "2005-06-14 06:00:00", "2005-06-14 08:00:00", "Plans");
        await InsertAsync(designer.User.Id, project.Id, team.Id, "2005-06-14 10:00:00", "2005-06-14 10:30:00", "Details");
        await InsertAsync(superAdmin.User.Id, project.Id, null, "2005-06-15 07:00:00", "2005-06-15 08:00:00", "Review");
        // someone away with pay from the 14th to the 16th
        var (_, _, traveller) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        await _steps.ExecuteAsync(
            "INSERT INTO time_off_requests (user_id, first_day, last_day, reason, status, is_paid, requested_at, decided_at) " +
            "VALUES (@u, '2005-06-14', '2005-06-16', 'Trip', 'approved', 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))",
            ("@u", traveller.User.Id));

        var year = await OkAsync<CompanyCalendarYearResponse>(Client.GetAsync("/api/company/calendar?year=2005", superAdmin.AccessToken));
        year.Year.ShouldBe(2005);
        year.Days.ShouldContain(d => d.Day == new DateOnly(2005, 6, 14) && d.Minutes >= 150 && d.People >= 1);
        year.Days.ShouldContain(d => d.Day == new DateOnly(2005, 6, 15) && d.Minutes >= 60);
        year.Days.ShouldAllBe(d => d.Day.Year == 2005);
        year.Days.ShouldContain(d => d.Day == new DateOnly(2005, 6, 14) && d.Off >= 1);
        year.Days.ShouldContain(d => d.Day == new DateOnly(2005, 6, 16) && d.Off >= 1);

        var day = await OkAsync<CompanyCalendarDayResponse>(Client.GetAsync("/api/company/calendar/days/2005-06-14", superAdmin.AccessToken));
        day.Holiday.ShouldBeNull();
        var worked = day.Projects.Single(p => p.Id == project.Id);
        worked.Minutes.ShouldBe(150);
        var person = worked.People.ShouldHaveSingleItem();
        person.ShouldSatisfyAllConditions(
            p => p.Id.ShouldBe(designer.User.Id),
            p => p.Department.ShouldBe(team.Name),
            p => p.Minutes.ShouldBe(150),
            p => p.Entries.Select(e => e.Description).ShouldBe(["Plans", "Details"]));
        day.Departments.ShouldContain(d => d.Name == team.Name && d.Minutes == 150 && d.People == 1);
        day.TimeOff.ShouldContain(o => o.Id == traveller.User.Id && o.Paid);
        day.TimeOff.ShouldNotContain(o => o.Id == designer.User.Id);

        var next = await OkAsync<CompanyCalendarDayResponse>(Client.GetAsync("/api/company/calendar/days/2005-06-15", superAdmin.AccessToken));
        next.Projects.Single(p => p.Id == project.Id).People.ShouldHaveSingleItem().Department.ShouldBeNull();

        await (await Client.GetAsync("/api/company/calendar?year=1999", superAdmin.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task A_day_names_its_holiday_and_only_those_who_see_the_company_open_the_calendar()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, employee) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var added = await Client.PostJsonAsync("/api/holidays", new { name = "Calendar day", days = new[] { "2096-02-11" } }, superAdmin.AccessToken);
        ((int)added.StatusCode).ShouldBe(201, await added.Content.ReadAsStringAsync());

        var day = await OkAsync<CompanyCalendarDayResponse>(Client.GetAsync("/api/company/calendar/days/2096-02-11", superAdmin.AccessToken));
        day.Holiday.ShouldBe("Calendar day");
        day.Minutes.ShouldBe(0);
        day.Projects.ShouldBeEmpty();

        ((int)(await Client.GetAsync("/api/company/calendar?year=2005", employee.AccessToken)).StatusCode).ShouldBe(403);
        ((int)(await Client.GetAsync("/api/company/calendar/days/2005-06-14", employee.AccessToken)).StatusCode).ShouldBe(403);
    }
}
