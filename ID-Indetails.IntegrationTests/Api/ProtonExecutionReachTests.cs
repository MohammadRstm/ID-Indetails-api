using System.Net;
using System.Text.Json.Nodes;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Proton;
using ID_Indetails.api.DTO.Response.SiteExpenses;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// What Proton reaches on an Execution site beyond its first actions, with a scripted model and every family switched
/// on: each card is proposed with nothing changed, its Confirm goes through the real endpoint's rules, and a caller
/// without the permission, or a record they can't see, is refused.
/// </summary>
public class ProtonExecutionReachTests(ProtonAllActionsApiFactory api) : IClassFixture<ProtonAllActionsApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;
    private ProjectTestSteps Projects => new(_steps);

    /// <param name="said">What the user typed: money amounts on a card must come from it.</param>
    private async Task<(ProtonReplyResponse Reply, JsonNode Result)> ProposeAsync(AuthResponse who, string tool, object input, string said = "Please make that change.")
    {
        api.Anthropic.Reset();
        api.Anthropic.Reply(FakeAnthropic.ToolUse(tool, input), FakeAnthropic.Text("Here is the change for you to confirm."));
        var response = await Client.PostJsonAsync("/api/proton/messages", new { text = said }, who.AccessToken);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        var result = JsonNode.Parse(api.Anthropic.ToolResults(1).Single()["content"]!.GetValue<string>())!;
        return (await response.ReadAsync<ProtonReplyResponse>(), result);
    }

    private async Task<ProtonActionOutcomeResponse> ConfirmAsync(AuthResponse who, ProtonReplyResponse reply)
    {
        var card = reply.PendingAction.ShouldNotBeNull();
        var response = await Client.PostJsonAsync($"/api/proton/actions/{card.Id}/confirm", new { reply.ConversationId }, who.AccessToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<ProtonActionOutcomeResponse>();
    }

    /// <summary>One read tool call on its own question: its result, the data under "data" or a refusal's "status".</summary>
    private async Task<JsonNode> CallAsync(AuthResponse who, string tool, object input)
    {
        api.Anthropic.Reset();
        api.Anthropic.Reply(FakeAnthropic.ToolUse(tool, input), FakeAnthropic.Text("Here it is."));
        var response = await Client.PostJsonAsync("/api/proton/messages", new { text = "Tell me about it" }, who.AccessToken);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return JsonNode.Parse(api.Anthropic.ToolResults(1).Single()["content"]!.GetValue<string>())!;
    }

    private async Task<T> OkAsync<T>(Task<HttpResponseMessage> request)
    {
        var response = await request;
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<T>();
    }

    private static string Today() => WorkEntryTestSteps.CompanyDay(DateTime.UtcNow).ToString("yyyy-MM-dd");

    /// <summary>
    /// Regression: a category that isn't one of the business's reached the card and was refused only once the user
    /// confirmed it. It is now checked when the card is made, for a new site expense and a correction alike, and a
    /// category named the way the user says it is saved under its code.
    /// </summary>
    [Fact]
    public async Task A_site_expense_category_is_checked_before_the_card()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var site = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Execution);
        var expenses = $"/api/projects/{site.Id}/site-expenses";

        var (refused, unknown) = await ProposeAsync(superAdmin, "propose_add_site_expenses",
            new { project_id = site.Id, items = new[] { new { name = "Sand", amount = 50m, category = "groceries" } } }, "Sand, 50");
        refused.PendingAction.ShouldBeNull();
        unknown["message"]!.GetValue<string>().ShouldContain("There is no expense category called groceries");
        unknown["message"]!.GetValue<string>().ShouldContain("materials");

        // its name as said, in any case, is its code
        var (card, _) = await ProposeAsync(superAdmin, "propose_add_site_expenses",
            new { project_id = site.Id, items = new[] { new { name = "Crane hire", amount = 80m, category = "Contractor" } } }, "The crane, 80");
        await ConfirmAsync(superAdmin, card);
        var crane = (await OkAsync<SiteExpenseListResponse>(Client.GetAsync(expenses, superAdmin.AccessToken))).Items.ShouldHaveSingleItem();
        crane.Category.ShouldBe("contractor");

        var (noFix, wrong) = await ProposeAsync(superAdmin, "propose_site_expense_step",
            new { project_id = site.Id, expense_id = crane.Id, step = "update", expense = new { category = "groceries" } }, "It was groceries");
        noFix.PendingAction.ShouldBeNull();
        wrong["message"]!.GetValue<string>().ShouldContain("There is no expense category called groceries");
        (await OkAsync<SiteExpenseListResponse>(Client.GetAsync(expenses, superAdmin.AccessToken))).Items.Single().Category.ShouldBe("contractor");
    }
}
