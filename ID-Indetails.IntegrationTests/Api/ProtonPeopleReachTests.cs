using System.Net;
using System.Text.Json.Nodes;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Proton;
using ID_Indetails.api.Proton.Actions;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// What Proton reaches in the company area and among people, with a scripted model: excused hours paid or not, time
/// off, holidays and the company calendar, who isn't logging, people lists, the company's settings and Proton's own
/// admin reads. Each action goes through its service, and only on the user's Confirm; each read only for those the
/// endpoint lets in. Pay never reaches the model.
/// </summary>
public class ProtonPeopleReachTests(ProtonAllActionsApiFactory api) : IClassFixture<ProtonAllActionsApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;

    /// <param name="said">What the user typed: values only the user may give must come from it.</param>
    private async Task<(ProtonReplyResponse Reply, JsonNode Result)> ProposeAsync(AuthResponse who, string tool, object input, string said = "Please make that change.")
    {
        api.Anthropic.Reset();
        api.Anthropic.Reply(FakeAnthropic.ToolUse(tool, input), FakeAnthropic.Text("Here is the change for you to confirm."));
        var response = await Client.PostJsonAsync("/api/proton/messages", new { text = said }, who.AccessToken);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        var result = JsonNode.Parse(api.Anthropic.ToolResults(1).Single()["content"]!.GetValue<string>())!;
        return (await response.ReadAsync<ProtonReplyResponse>(), result);
    }

    /// <summary>What a read tool gives the model (its whole result: <c>data</c>, or <c>error</c> and <c>message</c>).</summary>
    private async Task<JsonNode> ReadAsync(AuthResponse who, string tool, object input)
    {
        api.Anthropic.Reset();
        api.Anthropic.Reply(FakeAnthropic.ToolUse(tool, input), FakeAnthropic.Text("Here it is."));
        var response = await Client.PostJsonAsync("/api/proton/messages", new { text = "Show me." }, who.AccessToken);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return JsonNode.Parse(api.Anthropic.ToolResults(1).Single()["content"]!.GetValue<string>())!;
    }

    private async Task<ProtonActionOutcomeResponse> ConfirmAsync(AuthResponse who, ProtonReplyResponse reply)
    {
        var card = reply.PendingAction.ShouldNotBeNull();
        var response = await Client.PostJsonAsync($"/api/proton/actions/{card.Id}/confirm", new { reply.ConversationId }, who.AccessToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<ProtonActionOutcomeResponse>();
    }

    private async Task<T> OkAsync<T>(Task<HttpResponseMessage> request)
    {
        var response = await request;
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<T>();
    }

    private static string Change(ProtonReplyResponse reply, string label)
        => reply.PendingAction.ShouldNotBeNull().Preview.Changes.Single(c => c.Label == label).After;

    [Fact]
    public async Task An_excuse_is_paid_or_unpaid_only_as_the_user_said_and_keeps_their_note()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, designer) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var month = WorkEntryTestSteps.CompanyDay(DateTime.UtcNow).ToString("yyyy-MM");
        // excuses are read from the person's salary for the month, as the Salaries page shows them
        await _steps.SetJoinedOnAsync(designer.User.Id, "2026-01-01");
        await OkAsync<JsonNode>(Client.PostJsonAsync($"/api/employees/{designer.User.Id}/pay",
            new { amount = 1760m, currency = "USD", effectiveFrom = "2026-01-01" }, superAdmin.AccessToken));

        // the user didn't say whether it is paid: Proton is sent back to ask, and nothing is proposed
        var (unsaidCard, unsaid) = await ProposeAsync(superAdmin, "propose_hour_excuse", new { user_id = designer.User.Id, month, minutes = 45 });
        unsaidCard.PendingAction.ShouldBeNull();
        unsaid["message"]!.GetValue<string>().ShouldContain("paid or unpaid");

        var (card, _) = await ProposeAsync(superAdmin, "propose_hour_excuse",
            new { user_id = designer.User.Id, month, minutes = 45, is_paid = false, note = "Left early for a family matter" },
            "Excuse 45 minutes of her hours this month, unpaid: she left early for a family matter");
        Change(card, "Paid").ShouldBe("unpaid");
        Change(card, "Note").ShouldBe("Left early for a family matter");
        card.PendingAction!.Preview.Note!.ShouldContain("taken off their pay");
        var done = await ConfirmAsync(superAdmin, card);
        done.Status.ShouldBe(ID_Indetails.api.Enums.ProtonActionStatus.Succeeded, done.Message);

        var excuses = (await ReadAsync(superAdmin, "list_hour_excuses", new { user_id = designer.User.Id, month }))["data"]!.AsArray();
        var excuse = excuses.Single(e => e!["minutes"]?.GetValue<int>() == 45)!;
        excuse["is_paid"]!.GetValue<bool>().ShouldBeFalse();
        excuse["note"]!.GetValue<string>().ShouldBe("Left early for a family matter");

        // a paid one says so too
        var (paid, _) = await ProposeAsync(superAdmin, "propose_hour_excuse", new { user_id = designer.User.Id, month, minutes = 30, is_paid = true },
            "Excuse 30 minutes, paid");
        Change(paid, "Paid").ShouldBe("paid");
        paid.PendingAction!.Preview.Changes.ShouldNotContain(c => c.Label == "Note");
        await ConfirmAsync(superAdmin, paid);
        (await ReadAsync(superAdmin, "list_hour_excuses", new { user_id = designer.User.Id, month }))["data"]!.AsArray()
            .Single(e => e!["minutes"]?.GetValue<int>() == 30)!["is_paid"]!.GetValue<bool>().ShouldBeTrue();
    }
}
