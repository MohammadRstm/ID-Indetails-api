using System.Net;
using System.Text.Json.Nodes;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Proton;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>Every family of Proton's actions switched on, with Meta answered by the fake: for the service areas' reach.</summary>
public sealed class ProtonServicesApiFactory : ProtonApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        foreach (var family in new[] { "Lifecycle", "Deletes", "Access", "CompanyRules", "PayRules", "Money", "Messaging", "Website", "Social" })
        {
            builder.UseSetting($"Proton:Actions:{family}", "true");
        }

        builder.UseSetting("Proton:Actions:MaxConfirmedActionsPerHour", "500");
        builder.UseSetting("Social:Meta:Enabled", "true");
        builder.UseSetting("Social:Meta:AppId", "1000");
        builder.UseSetting("Social:Meta:AppSecret", "not a real secret");
        builder.UseSetting("Social:Meta:AccessToken", "not a real token");
        builder.UseSetting("Social:Meta:PageId", "111");
    }
}

/// <summary>
/// What Proton reaches in the service areas (the public website, Talent, Lead Search and Social media), with a scripted
/// model: each read for those who may read it and no one else, and each card proposed with nothing changed, confirmed
/// through the area's own service, and refused to someone without the endpoint's permission. Every test class shares
/// one database, so each test follows its own rows.
/// </summary>
public class ProtonServicesReachTests : IClassFixture<ProtonServicesApiFactory>
{
    private readonly ProtonServicesApiFactory _api;
    private readonly AuthTestSteps _steps;

    public ProtonServicesReachTests(ProtonServicesApiFactory api)
    {
        _api = api;
        _steps = new AuthTestSteps(api);
        ((MemoryCache)api.Services.GetRequiredService<IMemoryCache>()).Clear();
        api.Meta.Reset();
    }

    private HttpClient Client => _steps.Client;

    private static string Unique(string text) => $"{text} {Guid.NewGuid().ToString("N")[..6]}";

    /// <summary>One tool call on a question of its own, in the words <paramref name="said"/>: the reply and the tool's result.</summary>
    private async Task<(ProtonReplyResponse Reply, JsonNode Result)> AskAsync(AuthResponse who, string tool, object input, string said = "Please make that change.")
    {
        _api.Anthropic.Reset();
        _api.Anthropic.Reply(FakeAnthropic.ToolUse(tool, input), FakeAnthropic.Text("Here it is."));
        var response = await Client.PostJsonAsync("/api/proton/messages", new { text = said }, who.AccessToken);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        var result = JsonNode.Parse(_api.Anthropic.ToolResults(1).Single()["content"]!.GetValue<string>())!;
        return (await response.ReadAsync<ProtonReplyResponse>(), result);
    }

    private async Task<JsonNode> ReadAsync(AuthResponse who, string tool, object input)
    {
        var (_, result) = await AskAsync(who, tool, input, "Tell me about it.");
        result["status"]!.GetValue<string>().ShouldBe("ok", result.ToJsonString());
        return result["data"]!;
    }

    private async Task<string> StatusAsync(AuthResponse who, string tool, object input, string said = "Please make that change.")
        => (await AskAsync(who, tool, input, said)).Result["status"]!.GetValue<string>();

    private Task<HttpResponseMessage> TryConfirmAsync(AuthResponse who, ProtonReplyResponse reply)
        => Client.PostJsonAsync($"/api/proton/actions/{reply.PendingAction.ShouldNotBeNull().Id}/confirm", new { reply.ConversationId }, who.AccessToken);

    private async Task<ProtonActionOutcomeResponse> ConfirmAsync(AuthResponse who, ProtonReplyResponse reply)
    {
        var response = await TryConfirmAsync(who, reply);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<ProtonActionOutcomeResponse>();
    }

    private async Task<T> OkAsync<T>(Task<HttpResponseMessage> request)
    {
        var response = await request;
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<T>();
    }

    /// <summary>Someone of <paramref name="domain"/> given <paramref name="codes"/> by the super admin.</summary>
    private async Task<AuthResponse> GrantedAsync(AuthResponse superAdmin, string role, string domain, params string[] codes)
    {
        var (_, _, person) = await _steps.InviteAndAcceptAsync(superAdmin, role, domain);
        if (codes.Length > 0)
        {
            var grant = await Client.PutJsonAsync($"/api/users/{person.User.Id}/permissions",
                new { changes = codes.Select(code => new { code, action = "grant", reason = "Integration test" }) }, superAdmin.AccessToken);
            grant.IsSuccessStatusCode.ShouldBeTrue(await grant.Content.ReadAsStringAsync());
        }

        return person;
    }

    // ---- The website's content (the read declared the projects' endpoint until 14 December 2026) ----

    [Fact]
    public async Task The_websites_content_is_read_with_website_view_and_refused_without_it()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var viewer = await GrantedAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design, PermissionCodes.WebsiteView);
        var (_, _, outsider) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);

        (await ReadAsync(superAdmin, "get_website_content", new { }))["services"].ShouldNotBeNull();
        (await ReadAsync(viewer, "get_website_content", new { }))["social_links"].ShouldNotBeNull();

        (await StatusAsync(outsider, "get_website_content", new { }, "What does the website say?")).ShouldBe("forbidden");
        _api.Anthropic.ToolsOffered(0).ShouldNotContain("get_website_content");
    }
}
