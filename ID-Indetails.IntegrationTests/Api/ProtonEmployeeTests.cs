using System.Net;
using System.Text.Json.Nodes;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.Proton;
using ID_Indetails.api.DTO.Response.WorkEntries;
using ID_Indetails.api.Proton.Ui;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// Employees have Proton (decision 26): it reads only what they may see, opens their own pages, and proposes changes
/// to their own work only, each confirmed on a card, with the overtime the log form would show.
/// </summary>
public class ProtonEmployeeTests(ProtonApiFactory api) : IClassFixture<ProtonApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;

    private async Task<(ProtonReplyResponse Reply, JsonNode Result)> CallAsync(AuthResponse who, string tool, object input, string said = "Please do that.")
    {
        api.Anthropic.Reset();
        api.Anthropic.Reply(FakeAnthropic.ToolUse(tool, input), FakeAnthropic.Text("Done."));
        var response = await Client.PostJsonAsync("/api/proton/messages", new { text = said }, who.AccessToken);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        var result = JsonNode.Parse(api.Anthropic.ToolResults(1).Single()["content"]!.GetValue<string>())!;
        return (await response.ReadAsync<ProtonReplyResponse>(), result);
    }

    private async Task ConfirmAsync(AuthResponse who, ProtonReplyResponse reply)
    {
        var response = await Client.PostJsonAsync($"/api/proton/actions/{reply.PendingAction!.Id}/confirm", new { reply.ConversationId }, who.AccessToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    private async Task<List<WorkEntryResponse>> MineAsync(AuthResponse who)
        => (await (await Client.GetAsync("/api/me/work-entries?pageSize=50", who.AccessToken)).ReadAsync<PagedResponse<WorkEntryResponse>>()).Items.ToList();

    [Fact]
    public async Task An_employee_logs_edits_and_deletes_their_own_work_through_cards_and_no_one_elses()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var project = await new ProjectTestSteps(_steps).CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        var (_, _, designer) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var (_, _, colleague) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var theirStart = WorkEntryTestSteps.HoursAgo(30);
        var theirs = await new WorkEntryTestSteps(_steps).LogAsync(colleague.AccessToken, project.Id, theirStart, 60);

        // late evening work: past the day's hours, so the card says how much is overtime
        var yesterday = WorkEntryTestSteps.CompanyDay(DateTime.UtcNow).AddDays(-1);
        var (log, _) = await CallAsync(designer, "propose_log_work",
            new { project_id = project.Id, day = yesterday.ToString("yyyy-MM-dd"), start = "20:00", end = "22:30", description = "Night drawings" });
        var card = log.PendingAction.ShouldNotBeNull();
        card.Preview.Changes.Single(c => c.Label == "When").After.ShouldEndWith("20:00–22:30 (2 h 30)");
        card.Preview.Note!.ShouldContain("overtime");
        (await MineAsync(designer)).ShouldBeEmpty();

        await ConfirmAsync(designer, log);
        var entry = (await MineAsync(designer)).ShouldHaveSingleItem();
        entry.Minutes.ShouldBe(150);

        // days holding both entries on any weekday ("last week" holds yesterday only on a Monday): only the designer's comes back
        var (_, listed) = await CallAsync(designer, "list_my_work", new
        {
            period = "custom",
            from = WorkEntryTestSteps.CompanyDay(theirStart).ToString("yyyy-MM-dd"),
            to = yesterday.ToString("yyyy-MM-dd"),
        });
        listed["data"]!["entries"]!.AsArray().Select(e => e!["id"]!.GetValue<long>()).ShouldHaveSingleItem().ShouldBe(entry.Id);

        var (edit, _) = await CallAsync(designer, "propose_update_my_work", new { work_entry_id = entry.Id, end = "22:00" });
        await ConfirmAsync(designer, edit);
        (await MineAsync(designer)).Single().Minutes.ShouldBe(120);

        var (_, notMine) = await CallAsync(designer, "propose_delete_my_work", new { work_entry_id = theirs.Id });
        notMine.ToJsonString().ShouldContain("not_found");

        var (delete, _) = await CallAsync(designer, "propose_delete_my_work", new { work_entry_id = entry.Id });
        await ConfirmAsync(designer, delete);
        (await MineAsync(designer)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_hybrid_logs_on_a_site_with_its_work_type_and_the_percentage_they_said()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var site = await new ProjectTestSteps(_steps).CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Execution);
        var today = WorkEntryTestSteps.CompanyDay(DateTime.UtcNow);
        (await Client.PutJsonAsync($"/api/projects/{site.Id}/work-items",
                new { siteDeadline = today.AddDays(30), items = new[] { new { workTypeId = 6, deadline = today.AddDays(30) } } }, superAdmin.AccessToken))
            .IsSuccessStatusCode.ShouldBeTrue();
        var (_, _, hybrid) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        (await Client.PutJsonAsync($"/api/employees/{hybrid.User.Id}/hybrid", new { isHybrid = true }, superAdmin.AccessToken))
            .IsSuccessStatusCode.ShouldBeTrue();
        object Log(string? workType, int? pct) => new
        {
            project_id = site.Id, day = today.AddDays(-1).ToString("yyyy-MM-dd"), start = "10:00", end = "12:00", description = "Second coat",
            work_type = workType, progress_pct = pct,
        };

        // which work type, and a percentage in their own words, or it asks
        var (nothing, _) = await CallAsync(hybrid, "propose_log_work", Log(null, 45), "Two hours yesterday, now at 45%.");
        nothing.PendingAction.ShouldBeNull();
        var (guessed, _) = await CallAsync(hybrid, "propose_log_work", Log("Paint", 45), "Log two hours of paint yesterday.");
        guessed.PendingAction.ShouldBeNull();

        var (log, _) = await CallAsync(hybrid, "propose_log_work", Log("paint", 45), "Two hours of paint yesterday, now at 45%.");
        var card = log.PendingAction.ShouldNotBeNull();
        card.Preview.Changes.Single(c => c.Label == "Work type").After.ShouldBe("Paint");
        card.Preview.Changes.Single(c => c.Label == "Percentage").ShouldSatisfyAllConditions(c => c.Before.ShouldBe("0%"), c => c.After.ShouldBe("45%"));
        await ConfirmAsync(hybrid, log);
        var entry = (await MineAsync(hybrid)).ShouldHaveSingleItem();
        (entry.Project.Id, entry.WorkType, entry.ProgressPct).ShouldBe((site.Id, "Paint", 45));

        // an edit of the time alone keeps both
        var (edit, _) = await CallAsync(hybrid, "propose_update_my_work", new { work_entry_id = entry.Id, end = "11:30" });
        await ConfirmAsync(hybrid, edit);
        var edited = (await MineAsync(hybrid)).Single();
        (edited.Minutes, edited.WorkType, edited.ProgressPct).ShouldBe((90, "Paint", 45));
    }

    [Fact]
    public async Task An_employee_opens_their_own_pages_and_is_offered_no_one_elses_changes()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, designer) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);

        var (opened, _) = await CallAsync(designer, "open_page", new { page = "my_work" });
        opened.UiCommands.ShouldHaveSingleItem().Page.ShouldBe(ProtonPage.MyWork);

        // employees don't see their pay, so there is no pay page to open
        api.Anthropic.Reset();
        api.Anthropic.Reply(FakeAnthropic.ToolUse("open_page", new { page = "my_pay" }), FakeAnthropic.Text("Done."));
        var response = await Client.PostJsonAsync("/api/proton/messages", new { text = "Open my pay." }, designer.AccessToken);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        (await response.ReadAsync<ProtonReplyResponse>()).UiCommands.ShouldBeEmpty();
        api.Anthropic.ToolResults(1).ShouldHaveSingleItem().ToJsonString().ShouldContain("invalid");

        api.Anthropic.ToolsOffered(0).ShouldContain("propose_log_work");
        api.Anthropic.ToolsOffered(0).ShouldNotContain("propose_create_client");
        api.Anthropic.ToolsOffered(0).ShouldNotContain("list_work_entries");
    }
}
