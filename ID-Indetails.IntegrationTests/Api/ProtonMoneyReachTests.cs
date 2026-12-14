using System.Net;
using System.Text.Json.Nodes;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Projects;
using ID_Indetails.api.DTO.Response.Proton;
using ID_Indetails.api.Proton.Actions;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// What Proton reaches of Design projects and the money around every project, with a scripted model: each card is
/// proposed with what it will do and nothing changes until Confirm, which goes through the real endpoint's rules; a
/// caller without the permission is refused; another domain's record reads as not found; a value the user didn't give is
/// refused. Every test follows its own rows, since the classes share one database.
/// </summary>
public class ProtonMoneyReachTests(ProtonAllActionsApiFactory api) : IClassFixture<ProtonAllActionsApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;
    private ProjectTestSteps Projects => new(_steps);
    private WorkEntryTestSteps Work => new(_steps);

    /// <param name="said">What the user typed: amounts and addresses on a card must come from it.</param>
    private async Task<(ProtonReplyResponse Reply, JsonNode Result)> CallAsync(AuthResponse who, string tool, object input, string said = "Please make that change.")
    {
        api.Anthropic.Reset();
        api.Anthropic.Reply(FakeAnthropic.ToolUse(tool, input), FakeAnthropic.Text("Here it is."));
        var response = await Client.PostJsonAsync("/api/proton/messages", new { text = said }, who.AccessToken);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        var result = JsonNode.Parse(api.Anthropic.ToolResults(1).Single()["content"]!.GetValue<string>())!;
        return (await response.ReadAsync<ProtonReplyResponse>(), result);
    }

    private Task<HttpResponseMessage> TryConfirmAsync(AuthResponse who, ProtonReplyResponse reply)
        => Client.PostJsonAsync($"/api/proton/actions/{reply.PendingAction!.Id}/confirm", new { reply.ConversationId }, who.AccessToken);

    private async Task<ProtonActionOutcomeResponse> ConfirmAsync(AuthResponse who, ProtonReplyResponse reply)
    {
        var response = await TryConfirmAsync(who, reply);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<ProtonActionOutcomeResponse>();
    }

    private static string Status(JsonNode result) => result["status"]!.GetValue<string>();

    private static string Message(JsonNode result) => result["message"]!.GetValue<string>();

    private async Task<T> OkAsync<T>(Task<HttpResponseMessage> request)
    {
        var response = await request;
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<T>();
    }

    private async Task OkAsync(Task<HttpResponseMessage> request)
    {
        var response = await request;
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
    }

    /// <summary>A Design client project of 10,000 before TVA, with <paramref name="departmentIds"/>.</summary>
    private async Task<ProjectResponse> DesignProjectAsync(AuthResponse superAdmin, params long[] departmentIds)
    {
        var client = await Projects.CreateClientAsync(superAdmin.AccessToken, DomainCodes.Design);
        var created = await Client.PostJsonAsync("/api/projects", new
        {
            title = "Villa " + Guid.NewGuid().ToString("N")[..8],
            domainCode = DomainCodes.Design,
            clientId = client.Id,
            revenue = 10000m,
            tvaRate = 0m,
            departmentIds = departmentIds.Length > 0 ? departmentIds : [await _steps.DesignDepartmentAsync()],
        }, superAdmin.AccessToken);
        ((int)created.StatusCode).ShouldBe(201, await created.Content.ReadAsStringAsync());
        return await created.ReadAsync<ProjectResponse>();
    }

    /// <summary>A Design admin granted exactly <paramref name="codes"/> on top of an admin's defaults.</summary>
    private async Task<AuthResponse> DesignAdminAsync(AuthResponse superAdmin, params string[] codes)
    {
        var (_, _, admin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        if (codes.Length > 0)
        {
            await OkAsync(Client.PutJsonAsync($"/api/users/{admin.User.Id}/permissions",
                new { changes = codes.Select(code => new { code, action = "grant", reason = "Handles the money" }) }, superAdmin.AccessToken));
        }

        return admin;
    }

    /// <summary>
    /// Regression: the tool said hours waiting for their logger's department were "only dropped, never forced", while
    /// it (and the rule in docs/projects.md, "Departments") approves them by forcing: these hours alone go through,
    /// counted outside the project's departments, and the department isn't added.
    /// </summary>
    [Fact]
    public async Task Hours_waiting_for_a_department_are_approved_alone_by_forcing_or_turned_down_by_dropping()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        await Work.SetDesignSettingsAsync(superAdmin.AccessToken);
        var architecture = await _steps.DesignDepartmentAsync();
        var structure = await _steps.CreateTeamAsync(superAdmin, DomainCodes.Design, "Structure");
        var (_, _, engineer) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        await _steps.PutInTeamAsync(engineer.User.Id, structure.Id);
        var project = await DesignProjectAsync(superAdmin, architecture);
        await (await Work.TryLogAsync(engineer.AccessToken, project.Id, WorkEntryTestSteps.HoursAgoOnOneDay(4, 45), 45))
            .ShouldFailWithAsync(422, ErrorCodes.DepartmentNotOnProject);
        var waitingId = await _steps.ScalarAsync<long>(
            "SELECT id FROM blocked_changes WHERE project_id = @p AND kind = 'work_entry_department'", ("@p", project.Id));

        // forcing approves them: the card says what that does, and nothing is logged before Confirm
        var (approve, _) = await CallAsync(superAdmin, "propose_blocked_change", new { blocked_change_id = waitingId, step = "force" }, "Approve those hours");
        var card = approve.PendingAction.ShouldNotBeNull().Preview;
        card.Title.ShouldStartWith("Approve ");
        card.Note!.ShouldContain("without adding the department");
        (await _steps.ScalarAsync<long>("SELECT COUNT(*) FROM work_entries WHERE user_id = @u", ("@u", engineer.User.Id))).ShouldBe(0);

        await ConfirmAsync(superAdmin, approve);
        (await _steps.ScalarAsync<long>(
                "SELECT team_id FROM work_entries WHERE user_id = @u AND project_id = @p", ("@u", engineer.User.Id), ("@p", project.Id)))
            .ShouldBe(structure.Id);
        (await _steps.ScalarAsync<string>("SELECT status FROM blocked_changes WHERE id = @id", ("@id", waitingId))).ShouldBe("forced");
        (await OkAsync<ProjectDepartmentsResponse>(Client.GetAsync($"/api/projects/{project.Id}/departments", superAdmin.AccessToken)))
            .Departments.Select(d => d.Id).ShouldBe([architecture]);

        // a second wait is turned down by dropping it: nothing is logged
        await (await Work.TryLogAsync(engineer.AccessToken, project.Id, WorkEntryTestSteps.HoursAgoOnOneDay(2, 30), 30))
            .ShouldFailWithAsync(422, ErrorCodes.DepartmentNotOnProject);
        var secondId = await _steps.ScalarAsync<long>(
            "SELECT id FROM blocked_changes WHERE project_id = @p AND kind = 'work_entry_department' AND status = 'pending'", ("@p", project.Id));
        var (drop, _) = await CallAsync(superAdmin, "propose_blocked_change", new { blocked_change_id = secondId, step = "dismiss" }, "Turn those down");
        drop.PendingAction!.Preview.Note!.ShouldContain("turned down");
        await ConfirmAsync(superAdmin, drop);
        (await _steps.ScalarAsync<long>("SELECT COUNT(*) FROM work_entries WHERE user_id = @u", ("@u", engineer.User.Id))).ShouldBe(1);

        // without financial:view the tool is refused
        var plain = await DesignAdminAsync(superAdmin);
        var (_, refused) = await CallAsync(plain, "propose_blocked_change", new { blocked_change_id = waitingId, step = "dismiss" }, "Drop it");
        Status(refused).ShouldBe("forbidden");
    }
}
