using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.Reports;
using ID_Indetails.api.DTO.Response.WorkEntries;
using ID_Indetails.api.Enums;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// A hybrid's hours on Execution sites count wherever a person's time is counted, and a site is named only to those who
/// see Execution. The work is written straight to the database, on today's company day.
/// </summary>
public class HybridHoursTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;
    private ProjectTestSteps Projects => new(_steps);
    private WorkEntryTestSteps Work => new(_steps);

    private static readonly TimeZoneInfo Beirut = TimeZoneInfo.FindSystemTimeZoneById("Asia/Beirut");

    private async Task<T> OkAsync<T>(string url, AuthResponse who)
    {
        var response = await Client.GetAsync(url, who.AccessToken);
        ((int)response.StatusCode).ShouldBe(200, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<T>();
    }

    /// <summary>A Design employee who also works in Execution.</summary>
    private async Task<(string Email, AuthResponse Person)> HybridAsync(AuthResponse superAdmin)
    {
        var (email, _, person) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        (await Client.PutJsonAsync($"/api/employees/{person.User.Id}/hybrid", new { isHybrid = true }, superAdmin.AccessToken))
            .IsSuccessStatusCode.ShouldBeTrue();
        return (email, person);
    }

    /// <summary>Work on today's company day, from so many minutes after midnight.</summary>
    private Task LogTodayAsync(long userId, long projectId, int fromMinute, int minutes)
    {
        var midnight = TimeZoneInfo.ConvertTimeToUtc(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Beirut).Date, Beirut);
        var start = midnight.AddMinutes(fromMinute);
        return Work.InsertAsync(userId, projectId, start.ToString("yyyy-MM-dd HH:mm:ss"), start.AddMinutes(minutes).ToString("yyyy-MM-dd HH:mm:ss"));
    }

    [Fact]
    public async Task Hours_on_a_site_count_in_their_totals_and_the_site_is_named_only_to_those_who_see_execution()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var (email, hybrid) = await HybridAsync(superAdmin);
        var id = hybrid.User.Id;
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        var site = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Execution);
        await LogTodayAsync(id, project.Id, 1, 15);
        await LogTodayAsync(id, site.Id, 20, 30);

        // their own pages: both, by name
        var mine = await OkAsync<WorkSummaryResponse>("/api/me/work-summary", hybrid);
        (mine.TodayMinutes, mine.ThisWeekMinutes, mine.TotalMinutes, mine.EntryCount, mine.ProjectCount).ShouldBe((45, 45, 45, 2, 2));
        mine.ByProject.Select(p => (p.ProjectId, p.Domain, p.Minutes)).ShouldBe([(site.Id, DomainCodes.Execution, 30), (project.Id, DomainCodes.Design, 15)]);
        mine.OtherBusinesses.ShouldBeEmpty();
        var day = await OkAsync<MyDayResponse>("/api/me/day", hybrid);
        day.LoggedMinutes.ShouldBe(45);
        day.Entries.Select(e => e.Project.Domain).ShouldBe([DomainCodes.Design, DomainCodes.Execution]);
        (await OkAsync<PagedResponse<WorkEntryResponse>>("/api/me/work-entries", hybrid)).Items
            .Select(e => e.Project.Id).ShouldBe([site.Id, project.Id]);

        // a Design admin: the whole time, with the site's as Execution's alone
        var url = $"/api/employees/{id}/work-summary";
        var seen = await OkAsync<WorkSummaryResponse>(url, designAdmin);
        (seen.TodayMinutes, seen.TotalMinutes, seen.EntryCount).ShouldBe((45, 45, 2));
        seen.ByProject.ShouldHaveSingleItem().ProjectId.ShouldBe(project.Id);
        var other = seen.OtherBusinesses.ShouldHaveSingleItem();
        (other.Domain, other.Minutes, other.Entries).ShouldBe((DomainCodes.Execution, 30, 1));
        seen.Daily.ShouldHaveSingleItem().Tint.ShouldBe(project.Tint);
        // a search is about the projects they can see
        var searched = await OkAsync<WorkSummaryResponse>($"{url}?search={Uri.EscapeDataString(site.Title)}", designAdmin);
        searched.ByProject.ShouldBeEmpty();
        searched.OtherBusinesses.ShouldBeEmpty();

        var row = (await OkAsync<List<PersonWorkResponse>>($"/api/work/people?search={Uri.EscapeDataString(email)}", designAdmin)).ShouldHaveSingleItem();
        (row.WeekMinutes, row.TotalMinutes, row.Entries).ShouldBe((45, 45, 2));
        row.Focus!.ProjectId.ShouldBe(project.Id);
        var utilization = (await OkAsync<UtilizationResponse>("/api/reports/utilization", designAdmin)).People.Single(p => p.UserId == id);
        utilization.Projects.ShouldHaveSingleItem().ProjectId.ShouldBe(project.Id);
        var share = utilization.OtherBusinesses.ShouldHaveSingleItem();
        (share.Domain, share.Minutes).ShouldBe((DomainCodes.Execution, 30));
        var workload = $"/api/reports/workload/design?userId={id}";
        (await OkAsync<WorkloadResponse>(workload, designAdmin)).People.ShouldHaveSingleItem()
            .Projects.ShouldHaveSingleItem().ProjectId.ShouldBe(project.Id);
        foreach (var page in new[] { url, $"/api/work/people?search={Uri.EscapeDataString(email)}", "/api/reports/utilization", workload })
        {
            (await (await Client.GetAsync(page, designAdmin.AccessToken)).Content.ReadAsStringAsync()).ShouldNotContain(site.Title, customMessage: page);
        }

        // whoever sees both businesses gets the site by name
        var whole = await OkAsync<WorkSummaryResponse>(url, superAdmin);
        whole.ByProject.Select(p => p.ProjectId).ShouldBe([site.Id, project.Id]);
        whole.OtherBusinesses.ShouldBeEmpty();
        var focus = (await OkAsync<List<PersonWorkResponse>>($"/api/work/people?search={Uri.EscapeDataString(email)}", superAdmin)).ShouldHaveSingleItem().Focus!;
        (focus.ProjectId, focus.Domain).ShouldBe((site.Id, DomainCodes.Execution));
        (await OkAsync<WorkloadResponse>(workload, superAdmin)).People.ShouldHaveSingleItem()
            .Projects.Select(p => (p.ProjectId, p.Domain)).ShouldBe([(site.Id, DomainCodes.Execution), (project.Id, DomainCodes.Design)]);
    }

    [Fact]
    public async Task Someone_who_logged_only_on_a_site_this_week_is_logging()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var (_, _, idle) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var (_, hybrid) = await HybridAsync(superAdmin);
        var site = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Execution);
        await LogTodayAsync(hybrid.User.Id, site.Id, 1, 30);

        var page = await OkAsync<NotLoggingResponse>("/api/reports/not-logging", designAdmin);
        page.People.ShouldContain(p => p.Id == idle.User.Id);
        page.People.ShouldNotContain(p => p.Id == hybrid.User.Id);

        // the dashboard counts the same people, and its figures stay Design's
        var overview = await OkAsync<OverviewResponse>("/api/reports/overview", designAdmin);
        overview.Attention.Single(a => a.Kind == AttentionKind.NotLogging).Count.ShouldBe(page.People.Count);
        overview.ByProject.ShouldNotContain(p => p.ProjectId == site.Id);
    }

    [Fact]
    public async Task What_their_work_cost_is_shown_for_the_businesses_the_caller_sees()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, designAdmin) = await _steps.MoneyAdminAsync(superAdmin, DomainCodes.Design);
        var (_, hybrid) = await HybridAsync(superAdmin);
        (await Client.PostJsonAsync($"/api/employees/{hybrid.User.Id}/pay",
            new { amount = 4800m, currency = "USD", effectiveFrom = "2026-01-01" }, superAdmin.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        var site = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Execution);
        // Tuesday 10 February 2026: 2 hours on the project and 1 on the site
        await Work.InsertAsync(hybrid.User.Id, project.Id, "2026-02-10 07:00:00", "2026-02-10 09:00:00");
        await Work.InsertAsync(hybrid.User.Id, site.Id, "2026-02-10 11:00:00", "2026-02-10 12:00:00");

        var url = $"/api/employees/{hybrid.User.Id}/labour-cost";
        var whole = await OkAsync<EmployeeLabourCostResponse>(url, superAdmin);
        whole.EntryCount.ShouldBe(2);
        whole.ByProject.Select(p => (p.ProjectId, p.Domain)).ShouldBe([(project.Id, DomainCodes.Design), (site.Id, DomainCodes.Execution)]);

        var design = await OkAsync<EmployeeLabourCostResponse>(url, designAdmin);
        design.EntryCount.ShouldBe(1);
        design.ByProject.ShouldHaveSingleItem().ProjectId.ShouldBe(project.Id);
        // the same day's work costs the project the same, whoever asks
        design.AllTime.Usd.ShouldBe(whole.ByProject[0].Cost.Usd);
        design.AllTime.Usd.ShouldBeLessThan(whole.AllTime.Usd);
    }
}
