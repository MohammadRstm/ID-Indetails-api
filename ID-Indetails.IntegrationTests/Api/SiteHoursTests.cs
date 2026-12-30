using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.Execution;
using ID_Indetails.api.DTO.Response.Notifications;
using ID_Indetails.api.DTO.Response.Payroll;
using ID_Indetails.api.DTO.Response.Projects;
using ID_Indetails.api.DTO.Response.WorkEntries;
using ID_Indetails.api.Enums;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// Hours a hybrid logs on an Execution site: each says which of its work types it was on and how far along that is, the
/// site's progress follows the latest of them, and only whoever may see a site's hours is told how many there were.
/// </summary>
public class SiteHoursTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const int Paint = 6;
    private const int Furniture = 9;

    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;
    private ProjectTestSteps Projects => new(_steps);
    private WorkEntryTestSteps Work => new(_steps);

    private static DateOnly Today => WorkEntryTestSteps.CompanyDay(DateTime.UtcNow);

    private static async Task<T> OkAsync<T>(Task<HttpResponseMessage> request)
    {
        var response = await request;
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<T>();
    }

    private async Task<AuthResponse> HybridAsync(AuthResponse superAdmin)
    {
        var (_, _, person) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        (await Client.PutJsonAsync($"/api/employees/{person.User.Id}/hybrid", new { isHybrid = true }, superAdmin.AccessToken))
            .IsSuccessStatusCode.ShouldBeTrue();
        return person;
    }

    /// <summary>Paint and Furniture, half the site each.</summary>
    private Task<SiteProgressResponse> SetItemsAsync(long siteId, AuthResponse by, int? paintAt = null)
        => OkAsync<SiteProgressResponse>(Client.PutJsonAsync($"/api/projects/{siteId}/work-items", new
        {
            siteDeadline = Today.AddDays(30),
            items = new object[]
            {
                new { workTypeId = Paint, deadline = Today.AddDays(30), progressPct = paintAt },
                new { workTypeId = Furniture, deadline = Today.AddDays(30) },
            },
        }, by.AccessToken));

    private sealed record Setup(AuthResponse SuperAdmin, AuthResponse Admin, AuthResponse Hybrid, ProjectResponse Site, long Paint, long Furniture);

    /// <summary>A site with two work types, an Execution admin, and a hybrid who isn't on its staff.</summary>
    private async Task<Setup> SetUpAsync()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        await Work.SetDesignSettingsAsync(superAdmin.AccessToken);
        var (_, _, admin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Execution);
        var site = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Execution);
        var items = (await SetItemsAsync(site.Id, admin)).Items;
        return new Setup(superAdmin, admin, await HybridAsync(superAdmin), site, items[0].Id, items[1].Id);
    }

    /// <summary>45 minutes on one day, that began so many hours ago (or one more, near midnight: a test's entries are two hours apart).</summary>
    private static object Entry(long projectId, int hoursAgo, long? workItemId = null, int? progressPct = null)
    {
        var start = WorkEntryTestSteps.HoursAgoOnOneDay(hoursAgo, 45);
        return new { projectId, description = "Second coat", startedAt = start, endedAt = start.AddMinutes(45), workItemId, progressPct };
    }

    private Task<HttpResponseMessage> TryLogAsync(AuthResponse who, object entry) => Client.PostJsonAsync("/api/work-entries", entry, who.AccessToken);

    private Task<WorkEntryResponse> LogAsync(AuthResponse who, long siteId, int hoursAgo, long item, int pct)
        => OkAsync<WorkEntryResponse>(TryLogAsync(who, Entry(siteId, hoursAgo, item, pct)));

    private Task<SiteProgressResponse> ProgressAsync(long siteId, AuthResponse who)
        => OkAsync<SiteProgressResponse>(Client.GetAsync($"/api/projects/{siteId}/work-items", who.AccessToken));

    private async Task ShouldStandAsync(Setup s, int paint, int furniture, int site)
    {
        var progress = await ProgressAsync(s.Site.Id, s.Admin);
        (progress.Items[0].ProgressPct, progress.Items[1].ProgressPct, progress.ProgressPct).ShouldBe((paint, furniture, site));
    }

    [Fact]
    public async Task A_site_follows_the_latest_work_on_each_item_through_edits_deletes_and_restores()
    {
        var s = await SetUpAsync();
        var (hybrid, siteId) = (s.Hybrid, s.Site.Id);

        var first = await LogAsync(hybrid, siteId, 5, s.Paint, 40);
        first.ShouldSatisfyAllConditions(
            e => e.Project.Domain.ShouldBe(DomainCodes.Execution), e => e.WorkItemId.ShouldBe(s.Paint),
            e => e.WorkType.ShouldBe("Paint"), e => e.ProgressPct.ShouldBe(40), e => e.CanEdit.ShouldBeTrue());
        await ShouldStandAsync(s, 40, 0, 20);
        var last = (await ProgressAsync(siteId, s.Admin)).Items[0].LastReport!;
        (last.Kind, last.By.Id).ShouldBe((WorkItemReportKind.Work, hybrid.User.Id));

        // work done before it, logged after it, doesn't decide; later work does, and it may go down
        await LogAsync(hybrid, siteId, 7, s.Paint, 70);
        await ShouldStandAsync(s, 40, 0, 20);
        var latest = await LogAsync(hybrid, siteId, 3, s.Paint, 30);
        await ShouldStandAsync(s, 30, 0, 15);

        Task<WorkEntryResponse> EditAsync(long? item, int? pct)
            => OkAsync<WorkEntryResponse>(Client.PutJsonAsync($"/api/work-entries/{latest.Id}", Entry(siteId, 3, item, pct), hybrid.AccessToken));
        (await EditAsync(s.Paint, 50)).ProgressPct.ShouldBe(50);
        await ShouldStandAsync(s, 50, 0, 25);
        // an edit that says neither keeps both
        (await EditAsync(null, null)).ShouldSatisfyAllConditions(e => e.WorkItemId.ShouldBe(s.Paint), e => e.ProgressPct.ShouldBe(50));
        // put on another item, the first goes back to where the work before left it
        await EditAsync(s.Furniture, 80);
        await ShouldStandAsync(s, 40, 80, 60);

        (await Client.DeleteAsync($"/api/work-entries/{latest.Id}", hybrid.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
        await ShouldStandAsync(s, 40, 0, 20);
        await OkAsync<WorkEntryResponse>(Client.PostEmptyAsync($"/api/work-entries/{latest.Id}/restore", hybrid.AccessToken));
        await ShouldStandAsync(s, 40, 80, 60);

        // a correction made now stands over work that ended before it
        await OkAsync<SiteProgressResponse>(Client.PostJsonAsync(
            $"/api/projects/{siteId}/work-items/{s.Paint}/progress", new { progressPct = 65, reason = "Seen on site" }, s.Admin.AccessToken));
        await LogAsync(hybrid, siteId, 1, s.Paint, 90);
        await ShouldStandAsync(s, 65, 80, 72);

        var history = await OkAsync<SiteProgressHistoryResponse>(Client.GetAsync($"/api/projects/{siteId}/work-items/history", s.Admin.AccessToken));
        history.Reports.Where(r => r.WorkItemId == s.Paint).Select(r => (r.Kind, r.PreviousPct, r.ProgressPct)).ShouldBe(
        [
            (WorkItemReportKind.Work, (int?)null, 70), (WorkItemReportKind.Work, 70, 40),
            (WorkItemReportKind.Work, 40, 90), (WorkItemReportKind.Correction, 90, 65),
        ]);
    }

    [Fact]
    public async Task A_percentage_that_goes_down_is_told_to_the_site_s_leads_without_anyone_s_hours()
    {
        var s = await SetUpAsync();
        async Task<List<NotificationResponse>> ToldAsync(AuthResponse who)
            => (await OkAsync<PagedResponse<NotificationResponse>>(Client.GetAsync("/api/notifications?pageSize=100", who.AccessToken)))
                .Items.Where(n => n.Kind == NotificationKinds.SiteProgressDropped && n.Project!.Id == s.Site.Id).OrderBy(n => n.Id).ToList();
        static (string?, int, int, string?) Says(NotificationResponse n) => (
            n.Payload!.Value.GetProperty("workType").GetString(), n.Payload.Value.GetProperty("previousPct").GetInt32(),
            n.Payload.Value.GetProperty("progressPct").GetInt32(), n.Payload.Value.GetProperty("reason").GetString());

        // up, then down, then up again once the hours that said less are gone
        await LogAsync(s.Hybrid, s.Site.Id, 5, s.Paint, 40);
        var lower = await LogAsync(s.Hybrid, s.Site.Id, 3, s.Paint, 30);
        (await Client.DeleteAsync($"/api/work-entries/{lower.Id}", s.Hybrid.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
        await ShouldStandAsync(s, 40, 0, 20);

        var told = (await ToldAsync(s.Admin)).ShouldHaveSingleItem();
        told.Actor!.Id.ShouldBe(s.Hybrid.User.Id);
        Says(told).ShouldBe(("Paint", 40, 30, null));
        told.Payload!.Value.EnumerateObject().Select(p => p.Name)
            .ShouldBe(["projectTitle", "workType", "progressPct", "previousPct", "reason"], ignoreOrder: true);

        // a correction says why, and isn't told to whoever made it
        await OkAsync<SiteProgressResponse>(Client.PostJsonAsync(
            $"/api/projects/{s.Site.Id}/work-items/{s.Paint}/progress", new { progressPct = 25, reason = "Two rooms redone" }, s.Admin.AccessToken));
        (await ToldAsync(s.Admin)).Count.ShouldBe(1);
        (await ToldAsync(s.SuperAdmin)).Select(Says).ShouldBe([("Paint", 40, 30, null), ("Paint", 40, 25, "Two rooms redone")]);
        (await ToldAsync(s.Hybrid)).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_item_put_on_with_a_figure_is_there_until_work_after_it_says_otherwise()
    {
        var s = await SetUpAsync();
        var site = await Projects.CreateProjectAsync(s.SuperAdmin.AccessToken, DomainCodes.Execution);
        var paint = (await SetItemsAsync(site.Id, s.Admin, paintAt: 60)).Items[0].Id;
        // its figure counts from that morning: moved to an hour from now, then to 10 hours ago, whatever the time of day
        await _steps.ExecuteAsync("UPDATE project_work_item_changes SET changed_at = UTC_TIMESTAMP(3) + INTERVAL 1 HOUR WHERE work_item_id = @i", ("@i", paint));

        await LogAsync(s.Hybrid, site.Id, 3, paint, 10);
        (await ProgressAsync(site.Id, s.Admin)).Items[0].ProgressPct.ShouldBe(60);

        await _steps.ExecuteAsync("UPDATE project_work_item_changes SET changed_at = UTC_TIMESTAMP(3) - INTERVAL 10 HOUR WHERE work_item_id = @i", ("@i", paint));
        await LogAsync(s.Hybrid, site.Id, 1, paint, 75);
        (await ProgressAsync(site.Id, s.Admin)).Items[0].ProgressPct.ShouldBe(75);
    }

    [Fact]
    public async Task What_the_work_doesn_t_say_is_refused_at_its_own_field()
    {
        var s = await SetUpAsync();
        var siteId = s.Site.Id;
        async Task FieldAsync(string field, object entry)
            => (await (await TryLogAsync(s.Hybrid, entry)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed)).Errors!.Keys.ShouldContain(field);

        await FieldAsync("workItemId", Entry(siteId, 3));
        await FieldAsync("workItemId", Entry(siteId, 3, 999_999, 50));
        await FieldAsync("progressPct", Entry(siteId, 3, s.Paint));
        await FieldAsync("progressPct", Entry(siteId, 3, s.Paint, 101));

        // a Design project has neither
        var project = await Projects.CreateProjectAsync(s.SuperAdmin.AccessToken, DomainCodes.Design);
        await FieldAsync("workItemId", Entry(project.Id, 3, s.Paint, 50));

        // a site with no work types yet takes no hours, and isn't offered as if it did
        var bare = await Projects.CreateProjectAsync(s.SuperAdmin.AccessToken, DomainCodes.Execution);
        await (await TryLogAsync(s.Hybrid, Entry(bare.Id, 3, s.Paint, 50))).ShouldFailWithAsync(422, ErrorCodes.SiteNotSetUp);
        var sites = await OkAsync<List<MyProjectResponse>>(Client.GetAsync("/api/me/projects?domain=execution", s.Hybrid.AccessToken));
        sites.Single(p => p.Id == siteId).AcceptsWork.ShouldBeTrue();
        sites.Single(p => p.Id == bare.Id).AcceptsWork.ShouldBeFalse();
        sites.ShouldNotContain(p => p.Id == project.Id);
        // the phone app asks without a business, and gets Design's alone
        var mine = await OkAsync<List<MyProjectResponse>>(Client.GetAsync("/api/me/projects", s.Hybrid.AccessToken));
        mine.ShouldContain(p => p.Id == project.Id);
        mine.ShouldNotContain(p => p.Id == siteId);

        await ShouldStandAsync(s, 0, 0, 0);
    }

    [Fact]
    public async Task Only_hybrids_log_on_a_site()
    {
        var s = await SetUpAsync();
        var (_, _, designer) = await _steps.InviteAndAcceptAsync(s.SuperAdmin, RoleCodes.Employee, DomainCodes.Design);
        var (_, _, staff) = await _steps.InviteAndAcceptAsync(s.SuperAdmin, RoleCodes.Employee, DomainCodes.Execution);
        var entry = Entry(s.Site.Id, 3, s.Paint, 50);

        await (await TryLogAsync(designer, entry)).ShouldFailWithAsync(404, ErrorCodes.NotFound);
        await (await TryLogAsync(staff, entry)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await TryLogAsync(s.Admin, entry)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await ShouldStandAsync(s, 0, 0, 0);
    }

    [Fact]
    public async Task A_site_s_hours_are_for_its_leads_and_everyone_else_sees_only_its_progress()
    {
        var s = await SetUpAsync();
        var (siteId, hybrid) = (s.Site.Id, s.Hybrid);
        var entry = await LogAsync(hybrid, siteId, 3, s.Paint, 40);

        // an Execution admin: who worked, for how long and on what, but they don't comment on Design employees' work
        var work = await OkAsync<ProjectWorkResponse>(Client.GetAsync($"/api/projects/{siteId}/work", s.Admin.AccessToken));
        work.TotalMinutes.ShouldBe(45);
        (work.Contributors.ShouldHaveSingleItem().UserId, work.Contributors[0].Minutes).ShouldBe((hybrid.User.Id, 45));
        work.Contributors[0].LabourCost.ShouldBeNull();
        (await OkAsync<PagedResponse<WorkEntryResponse>>(Client.GetAsync($"/api/work-entries?projectId={siteId}", s.Admin.AccessToken)))
            .Items.ShouldHaveSingleItem().WorkType.ShouldBe("Paint");
        (await OkAsync<WorkEntryDetailResponse>(Client.GetAsync($"/api/work-entries/{entry.Id}", s.Admin.AccessToken))).Entry.Minutes.ShouldBe(45);
        var listed = (await OkAsync<PagedResponse<ProjectSummaryResponse>>(
            Client.GetAsync("/api/projects?domain=execution&sort=hours&pageSize=100", s.Admin.AccessToken))).Items.Single(p => p.Id == siteId);
        listed.Work!.TotalMinutes.ShouldBe(45);
        await (await Client.PostJsonAsync($"/api/work-entries/{entry.Id}/comments", new { body = "Good" }, s.Admin.AccessToken))
            .ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await OkAsync<WorkEntryCommentResponse>(
            Client.PostJsonAsync($"/api/work-entries/{entry.Id}/comments", new { body = "Good" }, s.SuperAdmin.AccessToken));
        // the timesheet says the work type and the percentage
        (await (await Client.GetAsync($"/api/work-entries/export?projectId={siteId}", s.SuperAdmin.AccessToken)).Content.ReadAsStringAsync())
            .ShouldContain(",Second coat,No,Paint,40,");

        // a colleague who works in both, the site's staff and a Design admin: no one's hours
        var colleague = await HybridAsync(s.SuperAdmin);
        var (_, _, staff) = await _steps.InviteAndAcceptAsync(s.SuperAdmin, RoleCodes.Employee, DomainCodes.Execution);
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(s.SuperAdmin, RoleCodes.Admin, DomainCodes.Design);
        await (await Client.GetAsync($"/api/projects/{siteId}/work", colleague.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.GetAsync($"/api/projects/{siteId}/work", staff.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.GetAsync($"/api/projects/{siteId}/work", designAdmin.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);
        await (await Client.GetAsync($"/api/work-entries/{entry.Id}", colleague.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);
        await (await Client.GetAsync($"/api/work-entries/{entry.Id}", designAdmin.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);
        // the one page that would add a site's hours up isn't given for a site
        await (await Client.GetAsync($"/api/me/projects/{siteId}/work", colleague.AccessToken)).ShouldFailWithAsync(422, ErrorCodes.NotForThisDomain);
        await (await Client.GetAsync("/api/projects?domain=execution&sort=hours", colleague.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        (await OkAsync<PagedResponse<ProjectSummaryResponse>>(Client.GetAsync("/api/projects?domain=execution&pageSize=100", colleague.AccessToken)))
            .Items.Single(p => p.Id == siteId).Work.ShouldBeNull();

        // who reported and how far along: to both, with nothing said of how long it took
        foreach (var person in new[] { colleague, staff })
        {
            foreach (var url in new[] { $"/api/projects/{siteId}/work-items", $"/api/projects/{siteId}/work-items/history" })
            {
                var body = await (await Client.GetAsync(url, person.AccessToken)).Content.ReadAsStringAsync();
                body.ShouldContain("\"progressPct\":40", customMessage: url);
                body.ShouldNotContain("minutes", Case.Insensitive, url);
                body.ShouldNotContain("startedAt", customMessage: url);
            }
        }

        var seen = (await OkAsync<List<MyProjectResponse>>(Client.GetAsync("/api/me/projects?domain=execution", colleague.AccessToken))).Single(p => p.Id == siteId);
        seen.MyMinutes.ShouldBe(0);
        seen.Contributors.ShouldHaveSingleItem().Id.ShouldBe(hybrid.User.Id);
    }

    [Fact]
    public async Task Refused_hours_stop_counting_and_undone_they_count_again()
    {
        var s = await SetUpAsync();
        await LogAsync(s.Hybrid, s.Site.Id, 5, s.Paint, 40);
        var log = await LogAsync(s.Hybrid, s.Site.Id, 3, s.Paint, 70);
        await ShouldStandAsync(s, 70, 0, 35);

        var refused = await OkAsync<List<RefusedHoursResponse>>(Client.PostJsonAsync("/api/work-entries/refusals", new
        {
            userId = s.Hybrid.User.Id,
            logs = new[] { new { entryId = log.Id, startedAt = log.StartedAt, endedAt = log.EndedAt, parts = new[] { new { startedAt = log.StartedAt, endedAt = log.EndedAt } } } },
            reason = "Not on this site",
            allowRelog = false,
        }, s.SuperAdmin.AccessToken));
        await ShouldStandAsync(s, 40, 0, 20);

        (await Client.DeleteAsync($"/api/work-entries/refusals/{refused.ShouldHaveSingleItem().Id}", s.SuperAdmin.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
        await ShouldStandAsync(s, 70, 0, 35);
    }

    [Fact]
    public async Task Hours_that_would_take_a_site_s_profit_to_zero_wait_and_count_once_let_through()
    {
        var s = await SetUpAsync();
        (await Client.PostJsonAsync($"/api/employees/{s.Hybrid.User.Id}/pay",
            new { amount = 1600m, currency = "USD", effectiveFrom = "2026-01-01" }, s.SuperAdmin.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
        var site = await Projects.CreateProjectAsync(s.SuperAdmin.AccessToken, DomainCodes.Execution, projectFee: 5m);
        var paint = (await SetItemsAsync(site.Id, s.Admin)).Items[0].Id;

        var start = WorkEntryTestSteps.HoursAgo(3);
        var error = await (await TryLogAsync(s.Hybrid,
                new { projectId = site.Id, description = "Second coat", startedAt = start, endedAt = start.AddMinutes(120), workItemId = paint, progressPct = 40 }))
            .ShouldFailWithAsync(422, ErrorCodes.ProfitFloor);
        (await ProgressAsync(site.Id, s.Admin)).ProgressPct.ShouldBe(0);

        var forced = await OkAsync<BlockedChangeResponse>(Client.PostEmptyAsync($"/api/blocked-changes/{error.BlockedChangeId}/force", s.SuperAdmin.AccessToken));
        forced.Kind.ShouldBe(BlockedChangeKind.WorkEntryCreate);
        var progress = await ProgressAsync(site.Id, s.Admin);
        (progress.Items[0].ProgressPct, progress.ProgressPct).ShouldBe((40, 20));
        progress.Items[0].LastReport!.By.Id.ShouldBe(s.Hybrid.User.Id);
        (await _steps.ScalarAsync<long>("SELECT COUNT(*) FROM work_entries WHERE project_id = @p AND work_item_id = @i AND progress_pct = 40",
            ("@p", site.Id), ("@i", paint))).ShouldBe(1);
    }

    [Fact]
    public async Task A_day_split_between_a_project_and_a_site_costs_each_its_part_and_leaves_the_site_s_cash_alone()
    {
        var s = await SetUpAsync();
        // 3,200 a month is 20 an hour in February 2026 (160 paid hours), and its overtime is set at 20 too
        (await Client.PostJsonAsync($"/api/employees/{s.Hybrid.User.Id}/pay",
            new { amount = 3200m, overtimeRate = 20m, currency = "USD", effectiveFrom = "2026-01-01" }, s.SuperAdmin.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
        var project = await Projects.CreateProjectAsync(s.SuperAdmin.AccessToken, DomainCodes.Design, revenue: 10_000m);
        // Tuesday 10 February 2026, 09:00-13:00 on the project and 13:00-17:00 on the site: 8 hours and the paid break
        await Work.InsertAsync(s.Hybrid.User.Id, project.Id, "2026-02-10 07:00:00", "2026-02-10 11:00:00");
        await Work.InsertAsync(s.Hybrid.User.Id, s.Site.Id, "2026-02-10 11:00:00", "2026-02-10 15:00:00");

        async Task<ProjectMoneyResponse> MoneyAsync(long id)
            => (await OkAsync<ProjectResponse>(Client.GetAsync($"/api/projects/{id}", s.SuperAdmin.AccessToken))).Money!;
        // 9 paid hours at 20 are 180, shared to the cent
        (await MoneyAsync(project.Id)).Cost.Labour.ShouldBe(91.67m);
        var money = await MoneyAsync(s.Site.Id);
        (money.Cost.Labour, money.Cost.Total, money.Profit).ShouldBe((88.33m, 88.33m, 911.67m));

        // salaries aren't paid from the site's account, so its cash stays and its rows still add up to it
        var figures = await OkAsync<AccountFiguresResponse>(Client.GetAsync($"/api/projects/{s.Site.Id}/account-figures", s.SuperAdmin.AccessToken));
        (figures.Costs.StaffUsd, figures.Costs.TotalUsd, figures.ProfitUsd).ShouldBe((88.33m, 88.33m, 911.67m));
        figures.CashInAccountUsd.ShouldBe(0m);
        figures.ByLabel.Sum(r => r.RestUsd).ShouldBe(0m);

        // the month's salary names both, each in its own business
        await _steps.SetJoinedOnAsync(s.Hybrid.User.Id, "2026-01-01");
        var salary = await OkAsync<SalaryDetailResponse>(Client.GetAsync($"/api/company/salaries/{s.Hybrid.User.Id}?month=2026-02", s.SuperAdmin.AccessToken));
        salary.Projects.Select(p => (p.ProjectId, p.Domain, p.Title)).ShouldBe(
            [(project.Id, DomainCodes.Design, project.Title), (s.Site.Id, DomainCodes.Execution, s.Site.Title)], ignoreOrder: true);
    }

    [Fact]
    public async Task Work_logged_on_a_site_is_told_to_whoever_sees_both_businesses()
    {
        var s = await SetUpAsync();
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(s.SuperAdmin, RoleCodes.Admin, DomainCodes.Design);
        await Work.SetDesignSettingsAsync(s.SuperAdmin.AccessToken, notifyEntry: "all");
        try
        {
            var entry = await LogAsync(s.Hybrid, s.Site.Id, 3, s.Paint, 40);
            async Task<long> ToldAsync(AuthResponse who) => await _steps.ScalarAsync<long>(
                "SELECT COUNT(*) FROM notifications WHERE recipient_id = @r AND kind = @k AND subject_id = @e",
                ("@r", who.User.Id), ("@k", NotificationKinds.WorkLogged), ("@e", entry.Id));
            (await ToldAsync(s.SuperAdmin), await ToldAsync(designAdmin), await ToldAsync(s.Admin)).ShouldBe((1L, 0L, 0L));
        }
        finally
        {
            await Work.SetDesignSettingsAsync(s.SuperAdmin.AccessToken);
        }
    }
}
