using System.Text;
using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Finance;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Company;
using ID_Indetails.api.DTO.Response.Payroll;
using ID_Indetails.api.DTO.Response.Projects;
using ID_Indetails.api.Services.MoneySummaries.Abstraction;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// Hours on sites in the company calendar, project pay, the timesheet and the reports, and only for those who may see
/// them. February 2026 under the seeded 9–5 week: 20 working days of 8 paid hours; Beirut is UTC+2.
/// </summary>
public class SiteHoursReportsTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const string Month = "from=2026-02-01&to=2026-02-28";

    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;
    private ProjectTestSteps Projects => new(_steps);

    private async Task<T> OkAsync<T>(string url, AuthResponse who)
    {
        var response = await Client.GetAsync(url, who.AccessToken);
        ((int)response.StatusCode).ShouldBe(200, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<T>();
    }

    private async Task<string> CsvAsync(string url, AuthResponse who)
    {
        var response = await Client.GetAsync(url, who.AccessToken);
        ((int)response.StatusCode).ShouldBe(200, await response.Content.ReadAsStringAsync());
        return Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync());
    }

    private sealed record Setup(AuthResponse SuperAdmin, AuthResponse DesignAdmin, AuthResponse Hybrid, ProjectResponse Project, ProjectResponse Site);

    /// <summary>
    /// A hybrid on 3,200 a month (20 an hour) who worked every working day of February but the last, a paid day off: 9:00
    /// to 13:00 on a project and 13:00 to 16:00 on a site. The Design admin may open the calendar and project pay.
    /// </summary>
    private async Task<Setup> SetUpAsync()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        await DoAsync(Client.PutJsonAsync($"/api/users/{designAdmin.User.Id}/permissions",
            new
            {
                changes = new[] { PermissionCodes.CompanyView, PermissionCodes.SalaryView }
                    .Select(code => new { code, action = "grant", reason = "Reads the reports" }),
            }, superAdmin.AccessToken));

        var (_, _, hybrid) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var id = hybrid.User.Id;
        await DoAsync(Client.PutJsonAsync($"/api/employees/{id}/hybrid", new { isHybrid = true }, superAdmin.AccessToken));
        await _steps.SetJoinedOnAsync(id, "2026-01-01");
        await DoAsync(Client.PostJsonAsync($"/api/employees/{id}/pay",
            new { amount = 3200m, currency = "USD", effectiveFrom = "2026-01-01" }, superAdmin.AccessToken));
        await DoAsync(Client.PostJsonAsync($"/api/employees/{id}/hour-excuses",
            new { month = "2026-02", kind = "days", days = new[] { "2026-02-27" }, isPaid = true }, superAdmin.AccessToken));

        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        var site = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Execution);
        var work = new WorkEntryTestSteps(_steps);
        for (var day = new DateOnly(2026, 2, 2); day < new DateOnly(2026, 2, 27); day = day.AddDays(1))
        {
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                await work.InsertAsync(id, project.Id, $"{day:yyyy-MM-dd} 07:00:00", $"{day:yyyy-MM-dd} 11:00:00");
                await work.InsertAsync(id, site.Id, $"{day:yyyy-MM-dd} 11:00:00", $"{day:yyyy-MM-dd} 14:00:00");
            }
        }

        return new Setup(superAdmin, designAdmin, hybrid, project, site);

        static async Task DoAsync(Task<HttpResponseMessage> call)
        {
            var response = await call;
            response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task Sites_hours_are_in_every_report_and_a_hybrids_month_adds_up_to_their_salary()
    {
        var s = await SetUpAsync();
        var (id, projectId, siteId) = (s.Hybrid.User.Id, s.Project.Id, s.Site.Id);

        // the money: what the project, the site, the paid leave and the overtime cost is the salary, to the cent
        var month = await OkAsync<CompanyOverviewResponse>($"/api/company/overview?{Month}", s.SuperAdmin);
        month.Domains.ShouldAllBe(d => d.Cost > 0m);
        (month.PaidLeave, month.OvertimePremium).ShouldBe((160m, 0m));
        (month.Domains.Sum(d => d.Cost) + month.PaidLeave + month.OvertimePremium).ShouldBe(3200m);

        // the reports' labour by person: one row, with both businesses' hours
        await using (var scope = api.Services.CreateAsyncScope())
        {
            var admin = s.SuperAdmin.User;
            scope.ServiceProvider.GetRequiredService<ICurrentUser>().ActAs(admin.Id, RoleCodes.SuperAdmin, null, "Reader");
            var labour = await scope.ServiceProvider.GetRequiredService<IDomainFinanceService>().CompanyLabourAsync(
                new FinancePeriodQuery { From = new DateOnly(2026, 2, 1), To = new DateOnly(2026, 2, 28) }, 5);
            var row = labour.ShouldHaveSingleItem();
            (row.UserId, row.Minutes, row.Usd).ShouldBe((id, 19 * 420, 3040m));
        }

        // the calendar: a site beside the project, each saying which business it is in
        const string day = "/api/company/calendar/days/2026-02-10";
        var tuesday = await OkAsync<CompanyCalendarDayResponse>(day, s.SuperAdmin);
        tuesday.Minutes.ShouldBe(420);
        tuesday.Projects.Select(p => (p.Id, p.Domain, p.Minutes)).ShouldBe(
            [(projectId, DomainCodes.Design, 240), (siteId, DomainCodes.Execution, 180)]);
        var year = await OkAsync<CompanyCalendarYearResponse>("/api/company/calendar?year=2026", s.SuperAdmin);
        year.Days.Single(d => d.Day == new DateOnly(2026, 2, 10)).Minutes.ShouldBe(420);

        // project pay, without the paid breaks
        const string pay = "/api/company/project-pay";
        const string february = "unit=month&date=2026-02-10";
        var paid = await OkAsync<ProjectPayResponse>($"{pay}?{february}", s.SuperAdmin);
        paid.Projects.Select(p => (p.ProjectId, p.Domain, p.Pay.Single().Total)).ShouldBe(
            [(projectId, DomainCodes.Design, 1520m), (siteId, DomainCodes.Execution, 1140m)]);
        (paid.DesignProjects, paid.Sites, paid.People).ShouldBe((1, 1, 1));
        (await OkAsync<ProjectPayResponse>($"{pay}?{february}&projectId={siteId}", s.SuperAdmin))
            .Projects.ShouldHaveSingleItem().ProjectId.ShouldBe(siteId);
        (await CsvAsync($"{pay}/export?{february}", s.SuperAdmin)).ShouldContain($"{s.Site.Title},{s.Site.Code},Execution,");

        // the timesheet
        var timesheet = $"/api/work-entries/export?userId={id}&from=2026-02-10&to=2026-02-10";
        var lines = (await CsvAsync(timesheet, s.SuperAdmin)).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        lines[0].ShouldContain(",Outside scope,Work type,Percentage,Hourly rate,");
        lines.Length.ShouldBe(3);
        lines[2].ShouldContain($",{s.Site.Title},");

        // a Design admin who may open them all finds Design's hours alone, and no site by name
        (await OkAsync<CompanyCalendarDayResponse>(day, s.DesignAdmin)).Minutes.ShouldBe(240);
        (await OkAsync<CompanyCalendarYearResponse>("/api/company/calendar?year=2026", s.DesignAdmin))
            .Days.Single(d => d.Day == new DateOnly(2026, 2, 10)).Minutes.ShouldBe(240);
        (await OkAsync<ProjectPayResponse>($"{pay}?{february}", s.DesignAdmin)).Sites.ShouldBe(0);
        foreach (var url in new[] { day, $"{pay}?{february}", $"{pay}/export?{february}", timesheet })
        {
            var body = await CsvAsync(url, s.DesignAdmin);
            body.ShouldContain(s.Project.Title, customMessage: url);
            body.ShouldNotContain(s.Site.Title, customMessage: url);
            body.ShouldNotContain("Work type", customMessage: url);
        }

        await (await Client.GetAsync($"{pay}?{february}&projectId={siteId}", s.DesignAdmin.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);
    }
}
