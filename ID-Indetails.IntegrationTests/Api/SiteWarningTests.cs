using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.Execution;
using ID_Indetails.api.DTO.Response.Notifications;
using ID_Indetails.api.DTO.Response.Projects;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Services.Notifications.Abstraction;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>What a site's lead and its owner are warned about: on the site's page, in the sites list, and once each in the bell.</summary>
public class SiteWarningTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const int Hvac = 1;
    private const int Sanitary = 2;
    private const int Paint = 6;
    private const int Furniture = 9;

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

    private async Task RunTwiceAsync()
    {
        for (var i = 0; i < 2; i++)
        {
            await using var scope = api.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IScheduledNotifications>().RunAsync(ScheduledCheck.SiteProgress);
        }
    }

    private async Task<List<NotificationResponse>> WarnedAsync(AuthResponse who, long siteId)
        => (await OkAsync<PagedResponse<NotificationResponse>>(Client.GetAsync("/api/notifications?pageSize=100", who.AccessToken)))
            .Items.Where(n => n.Kind == NotificationKinds.SiteProgressWarning && n.Project!.Id == siteId).ToList();

    private Task<SiteProgressResponse> SetItemsAsync(long siteId, AuthResponse by, DateOnly hvacDeadline, bool first)
        => OkAsync<SiteProgressResponse>(Client.PutJsonAsync($"/api/projects/{siteId}/work-items", new
        {
            siteDeadline = Today.AddDays(6),
            items = new object[]
            {
                new { workTypeId = Hvac, startsOn = Today.AddDays(-30), deadline = hvacDeadline, progressPct = first ? 50 : (int?)null },
                new { workTypeId = Sanitary, startsOn = Today.AddDays(-9), deadline = Today.AddDays(6), progressPct = first ? 70 : (int?)null },
                new { workTypeId = Paint, startsOn = Today.AddDays(-10), deadline = Today.AddDays(6) },
                new { workTypeId = Furniture, deadline = Today.AddDays(4) },
            },
        }, by.AccessToken));

    [Fact]
    public async Task Each_thing_that_needs_attention_is_told_once_to_the_site_s_owner_and_its_leads()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, admin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Execution);
        var (_, _, owner) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Execution);
        var (_, _, staff) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Execution);
        var site = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Execution);
        await _steps.ExecuteAsync("UPDATE projects SET start_date = @d, owner_id = @o WHERE id = @id",
            ("@d", Today.AddDays(-40).ToDateTime(TimeOnly.MinValue)), ("@o", owner.User.Id), ("@id", site.Id));
        var sanitary = (await SetItemsAsync(site.Id, admin, Today.AddDays(-2), first: true)).Items[1].Id;
        await _steps.ExecuteAsync("UPDATE project_work_item_changes SET changed_at = UTC_TIMESTAMP(3) - INTERVAL 8 DAY WHERE work_item_id = @i", ("@i", sanitary));

        Task<SiteProgressResponse> PageAsync() => OkAsync<SiteProgressResponse>(Client.GetAsync($"/api/projects/{site.Id}/work-items", staff.AccessToken));
        (await PageAsync()).Warnings.Select(w => (w.Kind, w.WorkType, w.Days)).ShouldBe(
        [
            (SiteWarningKind.DeadlineNear, (string?)null, 6),
            (SiteWarningKind.DeadlinePassed, "HVAC", 2),
            (SiteWarningKind.Quiet, "Sanitary", 8),
            (SiteWarningKind.Behind, "Paint", 6),
            (SiteWarningKind.DeadlineNear, "Furniture", 4),
        ]);
        (await OkAsync<PagedResponse<ProjectSummaryResponse>>(Client.GetAsync($"/api/projects?domain=execution&search={site.ProjectCode}", staff.AccessToken)))
            .Items.Single(p => p.Id == site.Id).LateWorkTypes.ShouldBe(1);

        await RunTwiceAsync();

        foreach (var who in new[] { owner, admin, superAdmin })
        {
            (await WarnedAsync(who, site.Id)).Count.ShouldBe(5);
        }

        (await WarnedAsync(staff, site.Id)).ShouldBeEmpty();
        var behind = (await WarnedAsync(owner, site.Id)).Single(n => n.Payload!.Value.GetProperty("warning").GetString() == "behind");
        behind.Actor.ShouldBeNull();
        // 10 of its 17 days are gone
        behind.Payload!.Value.ShouldSatisfyAllConditions(
            p => p.GetProperty("workType").GetString().ShouldBe("Paint"), p => p.GetProperty("progressPct").GetInt32().ShouldBe(0),
            p => p.GetProperty("plannedPct").GetInt32().ShouldBe(58), p => p.GetProperty("days").GetInt32().ShouldBe(6));

        // a new deadline that passes is told again, and nothing else is
        await SetItemsAsync(site.Id, admin, Today.AddDays(-1), first: false);
        await RunTwiceAsync();
        (await WarnedAsync(owner, site.Id)).Count.ShouldBe(6);

        // on hold, nothing needs attention
        await _steps.ExecuteAsync("UPDATE projects SET status = 'hold' WHERE id = @id", ("@id", site.Id));
        (await PageAsync()).Warnings.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_deadline_that_passed_long_ago_shows_on_the_site_but_isn_t_sent()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var old = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Execution);
        var recent = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Execution);
        foreach (var (id, days) in new[] { (old.Id, 8), (recent.Id, 7) })
        {
            await _steps.ExecuteAsync("UPDATE projects SET start_date = @s, target_date = @t WHERE id = @id",
                ("@s", Today.AddDays(-40).ToDateTime(TimeOnly.MinValue)), ("@t", Today.AddDays(-days).ToDateTime(TimeOnly.MinValue)), ("@id", id));
        }

        await RunTwiceAsync();

        var warning = (await OkAsync<SiteProgressResponse>(Client.GetAsync($"/api/projects/{old.Id}/work-items", superAdmin.AccessToken))).Warnings.ShouldHaveSingleItem();
        (warning.Kind, warning.WorkItemId, warning.Days).ShouldBe((SiteWarningKind.DeadlinePassed, (long?)null, 8));
        (await WarnedAsync(superAdmin, old.Id)).ShouldBeEmpty();
        (await WarnedAsync(superAdmin, recent.Id)).ShouldHaveSingleItem();
    }
}
