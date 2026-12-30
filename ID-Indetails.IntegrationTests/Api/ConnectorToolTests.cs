using System.Net;
using System.Text.Json.Nodes;
using ID_Indetails.api.Connector;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Billing;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.Connector;
using ID_Indetails.api.DTO.Response.Projects;
using ID_Indetails.api.Enums;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// Hourline used from Claude and ChatGPT, with MCP's own client in their place: what each person is offered, everyday changes
/// done at once, and sensitive ones that nothing but the person's own Confirm carries out.
/// </summary>
public class ConnectorToolTests(ConnectorApiFactory api) : IClassFixture<ConnectorApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);

    private HttpClient Client => _steps.Client;

    private ConnectorTestSteps Apps => new(api, _steps);

    private ProjectTestSteps Projects => new(_steps);

    private async Task<T> GetAsync<T>(AuthResponse who, string path) => await (await Client.GetAsync(path, who.AccessToken)).ReadAsync<T>();

    private async Task<int> PaymentsAsync(AuthResponse who, long projectId)
        => (await GetAsync<PagedResponse<PaymentResponse>>(who, $"/api/payments?projectId={projectId}")).Items.Count;

    private static Task<CallToolResult> PayAsync(McpClient app, long projectId, decimal amount = 1250.5m)
        => app.CallAsync("propose_record_payment", new { project_id = projectId, amount });

    private static Task<CallToolResult> AnswerAsync(McpClient app, JsonNode card, string? code, string decision = "confirm")
        => app.CallAsync("confirm_change", new { action_id = card["id"]!.GetValue<Guid>(), code, decision });

    [Fact]
    public async Task Claude_gets_every_tool_the_person_may_use_and_ChatGPT_a_short_list_that_reaches_the_rest()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        await using var claude = await Apps.ClaudeAsync(superAdmin);
        await using var chatGpt = await Apps.OpenAsync(await Apps.ConnectChatGptAsync(superAdmin));

        claude.ServerInstructions!.Length.ShouldBeLessThan(2_500);
        var full = (await claude.ListToolsAsync()).Select(t => t.ProtocolTool).ToList();
        full.Count.ShouldBeGreaterThan(200);
        full.ShouldAllBe(t => t.Annotations != null && t.Title != null);
        full.Select(t => t.Name).ShouldNotContain("find_tools");
        full.Select(t => t.Name).Intersect(ConnectorCatalog.LeftOut).ShouldBeEmpty();
        // pay is Proton's to neither read nor change, here either
        full.ShouldNotContain(t => t.Name.Contains("salary") || t.Name.Contains("_pay_"));

        var shortList = (await chatGpt.ListToolsAsync()).Select(t => t.Name).ToList();
        shortList.Count.ShouldBeLessThan(60);
        shortList.ShouldContain("find_tools");
        shortList.ShouldNotContain("get_social_analytics");

        var found = (await chatGpt.CallAsync("find_tools", new { words = "exchange rate" })).Data()["tools"]!.AsArray();
        found.Select(t => t!["name"]!.GetValue<string>()).ShouldContain(n => n.Contains("exchange_rate"));
    }

    [Fact]
    public async Task An_admin_is_offered_only_what_their_own_permissions_allow()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, admin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        (await Client.PutJsonAsync($"/api/users/{admin.User.Id}/permissions",
            new { changes = new[] { new { code = PermissionCodes.ConnectorUse, action = "grant", reason = "Uses Claude" } } }, superAdmin.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        var site = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Execution);
        await using var claude = await Apps.ClaudeAsync(admin);

        (await claude.ListToolsAsync()).Select(t => t.Name).ShouldNotContain("propose_record_payment");
        (await PayAsync(claude, project.Id)).Refused().ShouldContain("isn't allowed");
        (await claude.CallAsync("get_project", new { project_id = project.Id })).Text().ShouldContain(project.Title);
        // the other business reads as not there, and gives no link
        (await claude.CallAsync("get_project", new { project_id = site.Id })).Refused().ShouldNotContain(site.Title);
        (await claude.CallAsync("get_link", new { record = new { type = "project", id = site.Id } })).Refused();
    }

    [Fact]
    public async Task Getting_started_says_who_is_asking_and_what_the_money_means()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        await using var claude = await Apps.ClaudeAsync(superAdmin);

        var start = (await claude.CallAsync("get_started")).Data();

        start["user"]!.GetValue<string>().ShouldBe("Rana Haddad");
        start["role"]!.GetValue<string>().ShouldBe("super admin");
        start["money"]!.GetValue<string>().ShouldContain("agreed_profit");
        start["money"]!.GetValue<string>().ShouldNotContain("{{");
    }

    [Fact]
    public async Task An_everyday_change_is_done_at_once_and_says_where_it_shows()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        await using var claude = await Apps.ClaudeAsync(superAdmin);

        var done = (await claude.CallAsync("propose_add_requirement", new { project_id = project.Id, text = "Send the façade drawings" })).Data();

        done["status"]!.GetValue<string>().ShouldBe("done");
        done["link"]!.GetValue<string>().ShouldContain("/open?type=");
        (await claude.CallAsync("get_project_requirements", new { project_id = project.Id })).Text().ShouldContain("Send the façade drawings");
        (await _steps.ScalarAsync<string>("SELECT model FROM proton_actions WHERE user_id = @u", ("@u", superAdmin.User.Id))).ShouldBe("claude");
    }

    [Fact]
    public async Task An_everyday_change_the_AI_had_to_guess_at_waits_for_the_person()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        await using var claude = await Apps.ClaudeAsync(superAdmin);

        var waiting = (await claude.CallAsync("propose_add_requirement", new { project_id = project.Id, text = "Check the stairs", ask_first = true })).Data();
        waiting["status"]!.GetValue<string>().ShouldBe("waiting");
        (await claude.CallAsync("get_project_requirements", new { project_id = project.Id })).Text().ShouldNotContain("Check the stairs");

        var shown = await claude.CallAsync("show_confirm", new { action_id = waiting["action_id"]!.GetValue<Guid>() });
        (await AnswerAsync(claude, shown.Card(), shown.Code())).Card()["status"]!.GetValue<string>().ShouldBe("succeeded");
        (await claude.CallAsync("get_project_requirements", new { project_id = project.Id })).Text().ShouldContain("Check the stairs");
    }

    [Fact]
    public async Task A_sensitive_change_waits_on_its_card_and_only_the_cards_code_confirms_it_once()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, another) = await _steps.ActiveSuperAdminAsync();
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        await using var claude = await Apps.ClaudeAsync(superAdmin);

        var waiting = await PayAsync(claude, project.Id);
        var card = waiting.Card();
        var code = waiting.Code().ShouldNotBeNull();
        card["status"]!.GetValue<string>().ShouldBe("pending");
        card["app"]!.GetValue<string>().ShouldBe("Claude");
        card["changes"]!.ToJsonString().ShouldContain("USD 1,250.5");
        // what the AI reads holds the change and the link, and neither place it could look holds the code
        waiting.Text().ShouldContain($"/connect/change/{card["id"]!.GetValue<Guid>()}");
        waiting.Text().ShouldNotContain(code);
        waiting.StructuredContent!.Value.GetRawText().ShouldNotContain(code);
        (await PaymentsAsync(superAdmin, project.Id)).ShouldBe(0);

        // no code, a made-up one, and the right one from another person's or another connection's card
        (await AnswerAsync(claude, card, null)).Refused().ShouldContain("Only the user");
        (await AnswerAsync(claude, card, "guess")).Refused().ShouldContain("Only the user");
        await using var others = await Apps.ClaudeAsync(another);
        (await AnswerAsync(others, card, code)).Refused();
        (await others.CallAsync("change_status", new { action_id = card["id"]!.GetValue<Guid>() })).Refused();
        await using var second = await Apps.ClaudeAsync(superAdmin);
        (await AnswerAsync(second, card, code)).Refused().ShouldContain("Only the user");
        (await PaymentsAsync(superAdmin, project.Id)).ShouldBe(0);

        var done = (await AnswerAsync(claude, card, code)).Card();
        done["status"]!.GetValue<string>().ShouldBe("succeeded", done.ToJsonString());
        (await PaymentsAsync(superAdmin, project.Id)).ShouldBe(1);

        // a second press changes nothing, and the card says what became of it
        (await AnswerAsync(claude, card, code)).Card()["status"]!.GetValue<string>().ShouldBe("succeeded");
        (await PaymentsAsync(superAdmin, project.Id)).ShouldBe(1);
    }

    [Fact]
    public async Task A_change_can_be_cancelled_and_one_left_too_long_changes_nothing()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        await using var claude = await Apps.ClaudeAsync(superAdmin);

        var cancelled = await PayAsync(claude, project.Id);
        (await AnswerAsync(claude, cancelled.Card(), cancelled.Code(), "cancel")).Card()["status"]!.GetValue<string>().ShouldBe("cancelled");
        (await AnswerAsync(claude, cancelled.Card(), cancelled.Code())).Card()["status"]!.GetValue<string>().ShouldBe("cancelled");

        var late = await PayAsync(claude, project.Id, 300m);
        await _steps.ExecuteAsync("UPDATE proton_actions SET expires_at = UTC_TIMESTAMP(3) - INTERVAL 1 MINUTE WHERE user_id = @u AND status = 'pending'", ("@u", superAdmin.User.Id));
        (await claude.CallAsync("change_status", new { action_id = late.Card()["id"]!.GetValue<Guid>() })).Card()["status"]!.GetValue<string>().ShouldBe("expired");
        (await AnswerAsync(claude, late.Card(), late.Code())).Card()["status"]!.GetValue<string>().ShouldBe("expired");
        (await PaymentsAsync(superAdmin, project.Id)).ShouldBe(0);
    }

    [Fact]
    public async Task The_same_change_can_be_confirmed_on_its_page_in_Hourline_by_its_own_person_only()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, another) = await _steps.ActiveSuperAdminAsync();
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        await using var claude = await Apps.ClaudeAsync(superAdmin);
        var card = (await PayAsync(claude, project.Id)).Card();
        var page = $"/api/connector/changes/{card["id"]!.GetValue<Guid>()}";

        (await Client.GetAsync(page, another.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Client.PostEmptyAsync($"{page}/confirm", another.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var waiting = await GetAsync<ConnectorChangeResponse>(superAdmin, page);
        waiting.Status.ShouldBe(ProtonActionStatus.Pending);
        waiting.Check.ShouldBe("1250.5");

        var done = await (await Client.PostEmptyAsync($"{page}/confirm", superAdmin.AccessToken)).ReadAsync<ConnectorChangeResponse>();

        done.Status.ShouldBe(ProtonActionStatus.Succeeded, done.Message);
        (await PaymentsAsync(superAdmin, project.Id)).ShouldBe(1);
        (await claude.CallAsync("change_status", new { action_id = waiting.Id })).Card()["status"]!.GetValue<string>().ShouldBe("succeeded");
    }

    [Fact]
    public async Task A_change_can_not_be_put_off_to_a_later_time_which_its_card_would_not_say()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        await using var claude = await Apps.ClaudeAsync(superAdmin);

        (await claude.CallAsync("propose_add_requirement", new { project_id = project.Id, text = "Later", run_at = "2099-01-05T09:00" }))
            .Refused().ShouldContain("no input called 'run_at'");
        (await _steps.ScalarAsync<long>("SELECT COUNT(*) FROM proton_actions WHERE user_id = @u", ("@u", superAdmin.User.Id))).ShouldBe(0);
    }

    [Fact]
    public async Task A_wrong_input_is_answered_in_the_tools_own_words()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        await using var claude = await Apps.ClaudeAsync(superAdmin);

        var refused = (await claude.CallAsync("propose_add_requirement", new { project_id = 1, title = "Send the drawings" })).Refused();

        refused.ShouldContain("no input called 'title'");
        refused.ShouldNotContain("ID_Indetails");
    }

    [Fact]
    public async Task ChatGPT_reaches_a_tool_off_its_list_only_through_the_general_tool_of_its_kind()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        await using var chatGpt = await Apps.OpenAsync(await Apps.ConnectChatGptAsync(superAdmin));
        var pay = new { name = "propose_record_payment", input = new { project_id = project.Id, amount = 500m } };

        // told to the person as reading or everyday, a sensitive change is refused
        (await chatGpt.CallAsync("run_reading_tool", pay)).Refused();
        (await chatGpt.CallAsync("run_everyday_change", pay)).Refused();
        (await chatGpt.CallAsync("run_reading_tool", new { name = "open_page", input = new { page = "projects" } })).Refused();

        var waiting = await chatGpt.CallAsync("prepare_sensitive_change", pay);
        waiting.Card()["app"]!.GetValue<string>().ShouldBe("ChatGPT");
        (await AnswerAsync(chatGpt, waiting.Card(), waiting.Code())).Card()["status"]!.GetValue<string>().ShouldBe("succeeded");
        (await chatGpt.CallAsync("run_reading_tool", new { name = "list_payments", input = new { project_id = project.Id } })).Text().ShouldContain("500");
    }

    [Fact]
    public async Task What_Proton_would_open_is_a_link_with_ids_and_no_names()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        await using var claude = await Apps.ClaudeAsync(superAdmin);

        var record = (await claude.CallAsync("get_link", new { record = new { type = "project", id = project.Id, section = "requirements" } })).Data()["link"]!.GetValue<string>();
        record.ShouldContain($"id={project.Id}");
        record.ShouldContain("section=requirements");
        record.ShouldNotContain(project.Title);
        (await claude.CallAsync("get_link", new { page = new { page = "salaries" } })).Data()["link"]!.GetValue<string>().ShouldContain("page=salaries");
        (await claude.CallAsync("get_link", new { form = new { surface = "new_project", domain = "design" } })).Data()["link"]!.GetValue<string>().ShouldContain("surface=new_project");
        (await claude.CallAsync("get_link", new { list = "pages" })).Text().ShouldContain("salaries");
        (await claude.CallAsync("get_link")).Refused().ShouldContain("exactly one");
    }

    [Fact]
    public async Task Figures_from_an_earlier_call_are_totalled_in_code()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        await using var claude = await Apps.ClaudeAsync(superAdmin);
        foreach (var amount in new[] { 100m, 250.5m })
        {
            var waiting = await PayAsync(claude, project.Id, amount);
            (await AnswerAsync(claude, waiting.Card(), waiting.Code())).Card()["status"]!.GetValue<string>().ShouldBe("succeeded");
        }

        var dataset = (await claude.CallAsync("list_payments", new { project_id = project.Id })).Data()["datasets"]![0]!;
        dataset["forms"].ShouldBeNull();
        var total = (await claude.CallAsync("add_up", new { dataset = dataset["id"]!.GetValue<string>(), column = "amount_usd" }));

        total.Data()["data"]!["total"]!.GetValue<decimal>().ShouldBe(350.5m);
    }

    [Fact]
    public async Task The_card_is_a_page_the_apps_can_fetch_and_nothing_else_is()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        await using var claude = await Apps.ClaudeAsync(superAdmin);

        var page = (await claude.ReadResourceAsync(ConnectorCard.Uri)).Contents.ShouldHaveSingleItem().ShouldBeOfType<TextResourceContents>();
        page.MimeType.ShouldBe("text/html;profile=mcp-app");
        page.Text.ShouldContain("confirm_change");
        await Should.ThrowAsync<Exception>(async () => await claude.ReadResourceAsync("ui://hourline/other.html"));
    }
}
