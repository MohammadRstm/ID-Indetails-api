using System.Net;
using System.Text.Json.Nodes;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Connector;
using Microsoft.AspNetCore.WebUtilities;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// Connecting Claude or ChatGPT to a person: only the two apps, only with their secret, only on the person's yes, and only
/// for someone who may use it; and how a connection ends.
/// </summary>
public class ConnectorSignInTests(ConnectorApiFactory api) : IClassFixture<ConnectorApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);

    private HttpClient Client => _steps.Client;

    private ConnectorTestSteps Apps => new(api, _steps);

    private static async Task<string> ErrorAsync(HttpResponseMessage response)
        => JsonNode.Parse(await response.Content.ReadAsStringAsync())!["error"]!.GetValue<string>();

    [Fact]
    public async Task An_app_finds_out_how_to_sign_someone_in_from_the_first_refused_call()
    {
        var refused = await Apps.CallWithAsync(null);
        refused.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        refused.Headers.WwwAuthenticate.ToString().ShouldContain("resource_metadata=\"https://localhost/.well-known/oauth-protected-resource/mcp\"");

        var resource = JsonNode.Parse(await Client.GetStringAsync("/.well-known/oauth-protected-resource/mcp"))!;
        resource["resource"]!.GetValue<string>().ShouldBe("https://localhost/mcp");
        var server = JsonNode.Parse(await Client.GetStringAsync("/.well-known/oauth-authorization-server"))!;
        server["issuer"]!.GetValue<string>().ShouldBe(resource["authorization_servers"]![0]!.GetValue<string>());
        server["code_challenge_methods_supported"]![0]!.GetValue<string>().ShouldBe("S256");
    }

    [Fact]
    public async Task A_person_says_yes_on_Hourlines_own_page_and_the_app_gets_keys_that_open_only_the_connector()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var asked = new Dictionary<string, string?>
        {
            ["client_id"] = ConnectorApiFactory.ClaudeId, ["redirect_uri"] = ConnectorTestSteps.ClaudeReturn, ["response_type"] = "code",
            ["code_challenge"] = ConnectorTestSteps.Challenge, ["code_challenge_method"] = "S256", ["resource"] = "https://localhost/mcp", ["state"] = "state-1",
        };

        var page = await Client.GetAsync(QueryHelpers.AddQueryString("/oauth/authorize", asked));
        page.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        page.Headers.Location!.AbsolutePath.ShouldBe("/connect");
        QueryHelpers.ParseQuery(page.Headers.Location.Query)["state"].ToString().ShouldBe("state-1");
        var app = await (await Client.GetAsync($"/api/connector/app?clientId={ConnectorApiFactory.ClaudeId}", superAdmin.AccessToken)).ReadAsync<ConnectorAppResponse>();
        app.Name.ShouldBe("Claude");

        var answered = await (await Client.PostJsonAsync("/api/connector/answer", ConnectorTestSteps.Answer(), superAdmin.AccessToken)).ReadAsync<ConnectorAnswerResponse>();
        answered.RedirectTo.ShouldStartWith(ConnectorTestSteps.ClaudeReturn + "?");
        var back = QueryHelpers.ParseQuery(new Uri(answered.RedirectTo).Query);
        back["state"].ToString().ShouldBe("state-1");
        back["iss"].ToString().ShouldBe("https://localhost");

        var code = back["code"].ToString();
        var keys = await ConnectorTestSteps.KeysAsync(await Apps.SwapCodeAsync(code), ConnectorApiFactory.ClaudeId, ConnectorApiFactory.ClaudeSecret);
        (await Apps.CallWithAsync(keys.AccessKey)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // the code works once, the connector's key opens nothing else, and a staff key doesn't open the connector
        (await ErrorAsync(await Apps.SwapCodeAsync(code))).ShouldBe("invalid_grant");
        (await Client.GetAsync("/api/me", keys.AccessKey)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Client.GetAsync("/api/connector/connections", keys.AccessKey)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Apps.CallWithAsync(superAdmin.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Client.PostJsonAsync("/api/mobile/auth/refresh", new { refreshToken = keys.RenewalKey })).IsSuccessStatusCode.ShouldBeFalse();
    }

    [Fact]
    public async Task No_keys_without_the_apps_secret_its_proof_its_own_address_and_the_persons_yes()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();

        var wrongSecret = await Apps.SwapCodeAsync(await Apps.CodeAsync(superAdmin), secret: "guess");
        wrongSecret.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await ErrorAsync(wrongSecret)).ShouldBe("invalid_client");
        (await ErrorAsync(await Apps.SwapCodeAsync(await Apps.CodeAsync(superAdmin), verifier: "guess"))).ShouldBe("invalid_grant");
        (await ErrorAsync(await Apps.SwapCodeAsync(await Apps.CodeAsync(superAdmin), redirectUri: "https://claude.com/api/mcp/auth_callback"))).ShouldBe("invalid_grant");
        // Claude's code is no use to ChatGPT, even with its own secret
        (await ErrorAsync(await Apps.SwapCodeAsync(await Apps.CodeAsync(superAdmin), ConnectorApiFactory.ChatGptId, ConnectorApiFactory.ChatGptSecret))).ShouldBe("invalid_grant");

        // an address that isn't the app's never gets anything: the person stays on Hourline's page
        var elsewhere = ConnectorTestSteps.Answer(redirectUri: "https://evil.example.com/callback");
        (await Client.PostJsonAsync("/api/connector/answer", elsewhere, superAdmin.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var asked = await Client.GetAsync($"/oauth/authorize?client_id={ConnectorApiFactory.ClaudeId}&redirect_uri=https%3A%2F%2Fevil.example.com%2F&response_type=code");
        asked.Headers.Location!.Query.ShouldBe("?problem=unknown_app");

        var no = await (await Client.PostJsonAsync("/api/connector/answer", ConnectorTestSteps.Answer(allow: false), superAdmin.AccessToken)).ReadAsync<ConnectorAnswerResponse>();
        QueryHelpers.ParseQuery(new Uri(no.RedirectTo).Query)["error"].ToString().ShouldBe("access_denied");
    }

    [Fact]
    public async Task Only_someone_who_may_use_the_connector_can_connect_an_app_and_losing_the_permission_ends_its_calls()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, admin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        (await Client.PostJsonAsync("/api/connector/answer", ConnectorTestSteps.Answer(), admin.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        await SetPermissionAsync(superAdmin, admin, "grant");
        var keys = await Apps.ConnectClaudeAsync(admin);
        (await Apps.CallWithAsync(keys.AccessKey)).StatusCode.ShouldBe(HttpStatusCode.OK);

        await SetPermissionAsync(superAdmin, admin, "revoke");
        (await Apps.CallWithAsync(keys.AccessKey)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await ErrorAsync(await Apps.RenewAsync(keys))).ShouldBe("invalid_grant");
    }

    [Fact]
    public async Task A_person_sees_their_connected_apps_and_ending_one_stops_its_next_call()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, another) = await _steps.ActiveSuperAdminAsync();
        var claude = await Apps.ConnectClaudeAsync(superAdmin);
        var chatGpt = await Apps.ConnectChatGptAsync(superAdmin);

        var connections = await ConnectionsAsync(superAdmin);
        connections.Select(c => c.Name).ShouldBe(["Claude", "ChatGPT"], ignoreOrder: true);
        (await ConnectionsAsync(another)).ShouldBeEmpty();

        // a key replaced a moment ago would still renew, but not once its connection was ended
        var renewed = await ConnectorTestSteps.KeysAsync(await Apps.RenewAsync(claude), claude.ClientId, claude.ClientSecret);
        var claudes = connections.Single(c => c.Name == "Claude").Id;
        (await Client.DeleteAsync($"/api/connector/connections/{claudes}", another.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Client.DeleteAsync($"/api/connector/connections/{claudes}", superAdmin.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await Apps.CallWithAsync(claude.AccessKey)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await ErrorAsync(await Apps.RenewAsync(claude))).ShouldBe("invalid_grant");
        (await ErrorAsync(await Apps.RenewAsync(renewed))).ShouldBe("invalid_grant");
        (await _steps.ScalarAsync<long>("SELECT COUNT(*) FROM refresh_tokens WHERE user_id = @u AND client = 'claude' AND revoked_at IS NULL", ("@u", superAdmin.User.Id))).ShouldBe(0);
        (await Apps.CallWithAsync(chatGpt.AccessKey)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ConnectionsAsync(superAdmin)).ShouldHaveSingleItem().Name.ShouldBe("ChatGPT");
    }

    [Fact]
    public async Task A_renewal_key_is_replaced_at_each_use_and_an_old_one_coming_back_ends_the_connection()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var first = await Apps.ConnectClaudeAsync(superAdmin);
        var second = await ConnectorTestSteps.KeysAsync(await Apps.RenewAsync(first), first.ClientId, first.ClientSecret);
        second.RenewalKey.ShouldNotBe(first.RenewalKey);

        // Claude's servers may use the same key twice at nearly the same moment
        await ConnectorTestSteps.KeysAsync(await Apps.RenewAsync(first), first.ClientId, first.ClientSecret);
        (await Apps.CallWithAsync(second.AccessKey)).StatusCode.ShouldBe(HttpStatusCode.OK);

        await _steps.ExecuteAsync(
            "UPDATE refresh_tokens SET revoked_at = revoked_at - INTERVAL 1 HOUR WHERE user_id = @u AND revoked_at IS NOT NULL", ("@u", superAdmin.User.Id));
        (await ErrorAsync(await Apps.RenewAsync(first))).ShouldBe("invalid_grant");
        (await ErrorAsync(await Apps.RenewAsync(second))).ShouldBe("invalid_grant");
        (await Apps.CallWithAsync(second.AccessKey)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Ending_someones_sessions_ends_their_connected_apps_too()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, another) = await _steps.ActiveSuperAdminAsync();
        var keys = await Apps.ConnectClaudeAsync(another);

        var ended = await Client.PostJsonAsync($"/api/employees/{another.User.Id}/sessions/end", new { }, superAdmin.AccessToken);
        ended.IsSuccessStatusCode.ShouldBeTrue(await ended.Content.ReadAsStringAsync());

        (await Apps.CallWithAsync(keys.AccessKey)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await ErrorAsync(await Apps.RenewAsync(keys))).ShouldBe("invalid_grant");
    }

    private async Task<IReadOnlyList<ConnectorConnectionResponse>> ConnectionsAsync(AuthResponse person)
        => await (await Client.GetAsync("/api/connector/connections", person.AccessToken)).ReadAsync<List<ConnectorConnectionResponse>>();

    private async Task SetPermissionAsync(AuthResponse superAdmin, AuthResponse person, string action)
    {
        var response = await Client.PutJsonAsync($"/api/users/{person.User.Id}/permissions",
            new { changes = new[] { new { code = PermissionCodes.ConnectorUse, action, reason = "Uses Claude" } } }, superAdmin.AccessToken);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
    }
}

/// <summary>The same API with the connector left off, as it is unless a server sets it.</summary>
public class ConnectorOffTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Nothing_answers_at_the_connectors_addresses()
    {
        var client = api.CreateApiClient();
        foreach (var path in new[] { "/.well-known/oauth-protected-resource/mcp", "/.well-known/oauth-authorization-server", "/oauth/authorize" })
        {
            (await client.GetAsync(path)).StatusCode.ShouldBe(HttpStatusCode.NotFound, path);
        }

        // the same answer as any address the API doesn't have, with no word of a connector
        var nowhere = await client.PostAsync("/nothing-here", new StringContent("{}"));
        var connector = await client.PostAsync("/mcp", new StringContent("{}"));
        connector.StatusCode.ShouldBe(nowhere.StatusCode);
        connector.Headers.WwwAuthenticate.ToString().ShouldBe(nowhere.Headers.WwwAuthenticate.ToString());
    }
}
