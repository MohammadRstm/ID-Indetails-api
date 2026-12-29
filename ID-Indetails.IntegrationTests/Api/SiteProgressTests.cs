using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Execution;
using ID_Indetails.api.DTO.Response.Projects;
using ID_Indetails.api.Enums;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>An Execution site's progress by work type: setting it up, correcting it, and what the site's own percentage follows.</summary>
public class SiteProgressTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;
    private ProjectTestSteps Projects => new(_steps);

    private static DateOnly Today => WorkEntryTestSteps.CompanyDay(DateTime.UtcNow);

    private static async Task<T> OkAsync<T>(Task<HttpResponseMessage> request)
    {
        var response = await request;
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<T>();
    }

    private Task<SiteProgressResponse> GetAsync(long siteId, string token)
        => OkAsync<SiteProgressResponse>(Client.GetAsync($"/api/projects/{siteId}/work-items", token));

    private Task<ProjectResponse> ProjectAsync(long siteId, string token)
        => OkAsync<ProjectResponse>(Client.GetAsync($"/api/projects/{siteId}", token));

    private Task<HttpResponseMessage> SetAsync(long siteId, object body, string token) => Client.PutJsonAsync($"/api/projects/{siteId}/work-items", body, token);

    private Task<HttpResponseMessage> CorrectAsync(long siteId, long itemId, int progressPct, string token, string reason = "Checked on site")
        => Client.PostJsonAsync($"/api/projects/{siteId}/work-items/{itemId}/progress", new { progressPct, reason }, token);

    /// <summary>HVAC (type 1), Paint (6) and Furniture (9), sharing the site equally, all due with it in 60 days.</summary>
    private object ThreeItems(int? hvacAt = null) => new
    {
        siteDeadline = Today.AddDays(60),
        items = new object[]
        {
            new { workTypeId = 1, startsOn = Today, deadline = Today.AddDays(20), progressPct = hvacAt },
            new { workTypeId = 6, deadline = Today.AddDays(40) },
            new { workTypeId = 9, deadline = Today.AddDays(60) },
        },
    };

    private async Task<(AuthResponse SuperAdmin, AuthResponse Admin, ProjectResponse Site)> SiteAsync()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, admin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Execution);
        return (superAdmin, admin, await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Execution));
    }

    [Fact]
    public async Task An_Execution_admin_sets_a_site_up_and_its_progress_follows_its_items()
    {
        var (_, admin, site) = await SiteAsync();
        var before = await GetAsync(site.Id, admin.AccessToken);
        before.ShouldSatisfyAllConditions(p => p.IsSetUp.ShouldBeFalse(), p => p.Items.ShouldBeEmpty(), p => p.CanChange.ShouldBeTrue());

        var set = await OkAsync<SiteProgressResponse>(SetAsync(site.Id, ThreeItems(hvacAt: 60), admin.AccessToken));

        set.IsSetUp.ShouldBeTrue();
        set.EqualWeights.ShouldBeTrue();
        set.Deadline.ShouldBe(Today.AddDays(60));
        set.Items.Select(i => i.WorkType.Name).ShouldBe(["HVAC", "Paint", "Furniture"]);
        set.Items.Sum(i => i.Weight).ShouldBe(1);
        set.Items[0].ShouldSatisfyAllConditions(
            i => i.ProgressPct.ShouldBe(60), i => i.State.ShouldBe(WorkItemState.OnTrack), i => i.DaysLeft.ShouldBe(20),
            i => i.LastReport!.Kind.ShouldBe(WorkItemReportKind.Start), i => i.LastReport!.By.Id.ShouldBe(admin.User.Id));
        set.Items[1].State.ShouldBe(WorkItemState.NotStarted);
        // 60% of a third, rounded down
        set.ProgressPct.ShouldBe(20);
        var project = await ProjectAsync(site.Id, admin.AccessToken);
        (project.ProgressPct, project.TargetDate).ShouldBe((20, Today.AddDays(60)));

        var corrected = await OkAsync<SiteProgressResponse>(CorrectAsync(site.Id, set.Items[1].Id, 45, admin.AccessToken));
        corrected.Items[1].ProgressPct.ShouldBe(45);
        corrected.ProgressPct.ShouldBe(35);
        (await ProjectAsync(site.Id, admin.AccessToken)).ProgressPct.ShouldBe(35);

        // it may go down, with a reason
        (await OkAsync<SiteProgressResponse>(CorrectAsync(site.Id, set.Items[0].Id, 30, admin.AccessToken, "Two units taken out again"))).ProgressPct.ShouldBe(25);

        var history = await OkAsync<SiteProgressHistoryResponse>(Client.GetAsync($"/api/projects/{site.Id}/work-items/history", admin.AccessToken));
        history.Reports.Where(r => r.WorkItemId == set.Items[0].Id).Select(r => (r.Kind, r.PreviousPct, r.ProgressPct, r.Reason))
            .ShouldBe([(WorkItemReportKind.Start, (int?)null, 60, (string?)null), (WorkItemReportKind.Correction, 60, 30, "Two units taken out again")]);
        history.Overall.Select(p => p.ProgressPct).ShouldBe([20, 35, 25]);
    }

    [Fact]
    public async Task Requirements_and_the_hand_set_percentage_no_longer_move_a_site()
    {
        var (superAdmin, admin, site) = await SiteAsync();
        await _steps.ExecuteAsync("UPDATE projects SET progress_pct = 40 WHERE id = @id", ("@id", site.Id));

        // before it is set up, it keeps what it had
        await OkAsync<object>(Client.PostJsonAsync($"/api/projects/{site.Id}/requirements", new { text = "Pour the slab" }, admin.AccessToken));
        (await ProjectAsync(site.Id, admin.AccessToken)).ProgressPct.ShouldBe(40);
        await (await Client.PutJsonAsync($"/api/projects/{site.Id}/progress", new { progressPct = 70 }, superAdmin.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.NotForThisDomain);

        await OkAsync<SiteProgressResponse>(SetAsync(site.Id, ThreeItems(hvacAt: 60), admin.AccessToken));
        await OkAsync<object>(Client.PostJsonAsync($"/api/projects/{site.Id}/requirements", new { text = "Order the tiles" }, admin.AccessToken));
        (await ProjectAsync(site.Id, admin.AccessToken)).ProgressPct.ShouldBe(20);
    }

    [Fact]
    public async Task Taking_an_item_off_keeps_what_was_said_of_it_and_putting_it_back_picks_up_there()
    {
        var (_, admin, site) = await SiteAsync();
        var set = await OkAsync<SiteProgressResponse>(SetAsync(site.Id, ThreeItems(hvacAt: 60), admin.AccessToken));

        var fewer = await OkAsync<SiteProgressResponse>(SetAsync(site.Id, new
        {
            siteDeadline = Today.AddDays(60),
            items = new object[] { new { workTypeId = 6, deadline = Today.AddDays(40), weight = 0.25m }, new { workTypeId = 9, deadline = Today.AddDays(60), weight = 0.75m } },
        }, admin.AccessToken));
        fewer.Items.Select(i => (i.WorkType.Name, i.Weight)).ShouldBe([("Paint", 0.25m), ("Furniture", 0.75m)]);
        fewer.EqualWeights.ShouldBeFalse();
        fewer.ProgressPct.ShouldBe(0);
        await (await CorrectAsync(site.Id, set.Items[0].Id, 70, admin.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);

        var back = await OkAsync<SiteProgressResponse>(SetAsync(site.Id, ThreeItems(), admin.AccessToken));
        back.Items[0].ShouldSatisfyAllConditions(i => i.Id.ShouldBe(set.Items[0].Id), i => i.ProgressPct.ShouldBe(60));
        back.ProgressPct.ShouldBe(20);
    }

    [Fact]
    public async Task What_doesn_t_fit_the_site_is_refused_at_its_own_field()
    {
        var (_, admin, site) = await SiteAsync();
        async Task FieldAsync(string field, object body)
            => (await (await SetAsync(site.Id, body, admin.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed)).Errors!.Keys.ShouldContain(field);

        await FieldAsync("siteDeadline", new { items = new[] { new { workTypeId = 1, deadline = Today } } });
        await FieldAsync("items", new { siteDeadline = Today.AddDays(9), items = Array.Empty<object>() });
        await FieldAsync("items[0].deadline", new { siteDeadline = Today.AddDays(9), items = new[] { new { workTypeId = 1 } } });
        await FieldAsync("items[0].deadline", new { siteDeadline = Today.AddDays(9), items = new[] { new { workTypeId = 1, deadline = Today.AddDays(10) } } });
        await FieldAsync("items[0].workTypeId", new { siteDeadline = Today.AddDays(9), items = new[] { new { workTypeId = 999_999, deadline = Today } } });
        await FieldAsync("items[0].progressPct", new { siteDeadline = Today.AddDays(9), items = new[] { new { workTypeId = 1, deadline = Today, progressPct = 101 } } });

        var set = await OkAsync<SiteProgressResponse>(SetAsync(site.Id, ThreeItems(), admin.AccessToken));
        // one already there is corrected, with a reason, never quietly reset
        await FieldAsync("items[0].progressPct", ThreeItems(hvacAt: 10));
        (await (await CorrectAsync(site.Id, set.Items[0].Id, 10, admin.AccessToken, " ")).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed)).Errors!.Keys.ShouldContain("reason");
        (await (await CorrectAsync(site.Id, set.Items[0].Id, 0, admin.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed)).Errors!.Keys.ShouldContain("progressPct");
    }

    [Fact]
    public async Task Moving_the_site_s_deadline_earlier_names_the_items_it_would_cut_or_moves_them()
    {
        var (_, admin, site) = await SiteAsync();
        await OkAsync<SiteProgressResponse>(SetAsync(site.Id, ThreeItems(), admin.AccessToken));
        Task<HttpResponseMessage> EditAsync(DateOnly? targetDate, bool moveWorkItems = false)
            => Client.PutJsonAsync($"/api/projects/{site.Id}", new { title = site.Title, ownerId = site.Owner.Id, targetDate, moveWorkItems }, admin.AccessToken);

        var refused = await (await EditAsync(Today.AddDays(30))).ShouldFailWithAsync(422, ErrorCodes.WorkItemsPastDeadline);
        refused.Message.ShouldContain("Paint");
        refused.Message.ShouldContain("Furniture");
        refused.Message.ShouldNotContain("HVAC");
        await (await EditAsync(null)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        (await ProjectAsync(site.Id, admin.AccessToken)).TargetDate.ShouldBe(Today.AddDays(60));

        (await OkAsync<ProjectResponse>(EditAsync(Today.AddDays(30), moveWorkItems: true))).TargetDate.ShouldBe(Today.AddDays(30));
        (await GetAsync(site.Id, admin.AccessToken)).Items.Select(i => i.Deadline).ShouldBe([Today.AddDays(20), Today.AddDays(30), Today.AddDays(30)]);
    }

    [Fact]
    public async Task Everyone_on_Execution_reads_it_and_only_its_leads_change_it()
    {
        var (superAdmin, admin, site) = await SiteAsync();
        var (_, _, staff) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Execution);
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var set = await OkAsync<SiteProgressResponse>(SetAsync(site.Id, ThreeItems(), admin.AccessToken));

        (await GetAsync(site.Id, staff.AccessToken)).ShouldSatisfyAllConditions(p => p.Items.Count.ShouldBe(3), p => p.CanManage.ShouldBeFalse(), p => p.CanChange.ShouldBeFalse());
        await (await SetAsync(site.Id, ThreeItems(), staff.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await CorrectAsync(site.Id, set.Items[0].Id, 50, staff.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);

        // a site doesn't exist for Design, and a Design project has no work types
        await (await Client.GetAsync($"/api/projects/{site.Id}/work-items", designAdmin.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);
        await (await SetAsync(site.Id, ThreeItems(), designAdmin.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);
        var villa = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        await (await Client.GetAsync($"/api/projects/{villa.Id}/work-items", superAdmin.AccessToken)).ShouldFailWithAsync(422, ErrorCodes.NotForThisDomain);
    }

    [Fact]
    public async Task A_completed_site_reads_100_is_locked_and_reopened_goes_back_to_where_it_was()
    {
        var (superAdmin, admin, site) = await SiteAsync();
        var set = await OkAsync<SiteProgressResponse>(SetAsync(site.Id, ThreeItems(hvacAt: 60), admin.AccessToken));
        // one never set up, at 40% before it was closed
        var older = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Execution);
        await _steps.ExecuteAsync(
            "UPDATE projects SET progress_pct = 40 WHERE id = @id; INSERT INTO activity_events (domain_code, kind, occurred_at, project_id, subject_type, subject_id, amount, prev_amount, is_demo) " +
            "VALUES ('execution', 'progress_set', UTC_TIMESTAMP(3) - INTERVAL 1 DAY, @id, 'project', @id, 40, 0, 0)", ("@id", older.Id));

        foreach (var id in new[] { site.Id, older.Id })
        {
            (await OkAsync<ProjectResponse>(Client.PostEmptyAsync($"/api/projects/{id}/complete", superAdmin.AccessToken))).ProgressPct.ShouldBe(100);
        }

        (await GetAsync(site.Id, admin.AccessToken)).ShouldSatisfyAllConditions(
            p => p.ProgressPct.ShouldBe(100), p => p.CanManage.ShouldBeTrue(), p => p.CanChange.ShouldBeFalse(), p => p.Items[0].ProgressPct.ShouldBe(60));
        await (await CorrectAsync(site.Id, set.Items[0].Id, 90, admin.AccessToken)).ShouldFailWithAsync(422, ErrorCodes.ProjectLocked);

        (await OkAsync<ProjectResponse>(Client.PostEmptyAsync($"/api/projects/{site.Id}/reopen", superAdmin.AccessToken))).ProgressPct.ShouldBe(20);
        (await OkAsync<ProjectResponse>(Client.PostEmptyAsync($"/api/projects/{older.Id}/reopen", superAdmin.AccessToken))).ProgressPct.ShouldBe(40);
    }

    [Fact]
    public async Task An_archived_type_stays_on_the_sites_that_have_it_and_can_t_be_deleted()
    {
        var (_, admin, site) = await SiteAsync();
        var type = await OkAsync<WorkTypeResponse>(Client.PostJsonAsync("/api/work-types", new { name = "Pool " + Guid.NewGuid().ToString("N")[..6] }, admin.AccessToken));
        object Only() => new { siteDeadline = Today.AddDays(60), items = new[] { new { workTypeId = type.Id, deadline = Today.AddDays(9) } } };
        await OkAsync<SiteProgressResponse>(SetAsync(site.Id, Only(), admin.AccessToken));

        await (await Client.DeleteAsync($"/api/work-types/{type.Id}", admin.AccessToken)).ShouldFailWithAsync(422, ErrorCodes.WorkTypeInUse);
        await OkAsync<WorkTypeResponse>(Client.PostEmptyAsync($"/api/work-types/{type.Id}/archive", admin.AccessToken));

        (await OkAsync<SiteProgressResponse>(SetAsync(site.Id, Only(), admin.AccessToken))).Items.Single().WorkType.Archived.ShouldBeTrue();
        var other = await SiteAsync();
        await (await SetAsync(other.Site.Id, Only(), other.Admin.AccessToken)).ShouldFailWithAsync(422, ErrorCodes.WorkTypeArchived);
    }
}
