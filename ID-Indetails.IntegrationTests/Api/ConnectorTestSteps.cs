using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ID_Indetails.api.DTO.Response.Auth;
using Microsoft.AspNetCore.WebUtilities;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>The keys an app holds for one person's connection.</summary>
public sealed record ConnectorKeysHeld(string ClientId, string ClientSecret, string AccessKey, string RenewalKey);

/// <summary>Claude and ChatGPT as the connector sees them: connecting a person, keeping the keys, and calling tools over MCP.</summary>
public sealed class ConnectorTestSteps(ConnectorApiFactory api, AuthTestSteps steps)
{
    public const string ClaudeReturn = "https://claude.ai/api/mcp/auth_callback";
    public const string ChatGptReturn = "https://chatgpt.com/connector/oauth/test-1";
    public const string Verifier = "a-verifier-only-the-app-knows-0123456789-abcdef";

    public static string Challenge { get; } = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier)));

    private HttpClient Client => steps.Client;

    /// <summary>What the page sends when the person presses Allow, as Claude's own request had it.</summary>
    public static Dictionary<string, object?> Answer(bool allow = true, string clientId = ConnectorApiFactory.ClaudeId, string redirectUri = ClaudeReturn) => new()
    {
        ["allow"] = allow,
        ["clientId"] = clientId,
        ["redirectUri"] = redirectUri,
        ["responseType"] = "code",
        ["codeChallenge"] = Challenge,
        ["codeChallengeMethod"] = "S256",
        ["resource"] = "https://localhost/mcp",
        ["state"] = "state-1",
    };

    /// <summary>The person presses Allow, and the app gets the code.</summary>
    public async Task<string> CodeAsync(AuthResponse person, Dictionary<string, object?>? answer = null)
    {
        var response = await Client.PostJsonAsync("/api/connector/answer", answer ?? Answer(), person.AccessToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var back = new Uri(JsonNode.Parse(await response.Content.ReadAsStringAsync())!["redirectTo"]!.GetValue<string>());
        return QueryHelpers.ParseQuery(back.Query)["code"].ToString();
    }

    public Task<HttpResponseMessage> TokenAsync(params (string Name, string Value)[] form)
        => Client.PostAsync("/oauth/token", new FormUrlEncodedContent(form.Select(f => KeyValuePair.Create(f.Name, f.Value))));

    public Task<HttpResponseMessage> SwapCodeAsync(
        string code, string clientId = ConnectorApiFactory.ClaudeId, string secret = ConnectorApiFactory.ClaudeSecret, string redirectUri = ClaudeReturn, string verifier = Verifier)
        => TokenAsync(("grant_type", "authorization_code"), ("client_id", clientId), ("client_secret", secret), ("code", code), ("redirect_uri", redirectUri), ("code_verifier", verifier));

    public Task<HttpResponseMessage> RenewAsync(ConnectorKeysHeld keys, string? renewalKey = null)
        => TokenAsync(("grant_type", "refresh_token"), ("client_id", keys.ClientId), ("client_secret", keys.ClientSecret), ("refresh_token", renewalKey ?? keys.RenewalKey));

    public static async Task<ConnectorKeysHeld> KeysAsync(HttpResponseMessage response, string clientId, string secret)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        var keys = JsonNode.Parse(body)!;
        return new(clientId, secret, keys["access_token"]!.GetValue<string>(), keys["refresh_token"]!.GetValue<string>());
    }

    public async Task<ConnectorKeysHeld> ConnectClaudeAsync(AuthResponse person)
        => await KeysAsync(await SwapCodeAsync(await CodeAsync(person)), ConnectorApiFactory.ClaudeId, ConnectorApiFactory.ClaudeSecret);

    public async Task<ConnectorKeysHeld> ConnectChatGptAsync(AuthResponse person)
    {
        var code = await CodeAsync(person, Answer(clientId: ConnectorApiFactory.ChatGptId, redirectUri: ChatGptReturn));
        return await KeysAsync(
            await SwapCodeAsync(code, ConnectorApiFactory.ChatGptId, ConnectorApiFactory.ChatGptSecret, ChatGptReturn),
            ConnectorApiFactory.ChatGptId, ConnectorApiFactory.ChatGptSecret);
    }

    /// <summary>The app's side of MCP, with its own real client.</summary>
    public Task<McpClient> OpenAsync(ConnectorKeysHeld keys) => McpClient.CreateAsync(new HttpClientTransport(
        new HttpClientTransportOptions
        {
            Endpoint = new Uri("https://localhost/mcp"),
            TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = $"Bearer {keys.AccessKey}" },
        },
        api.CreateApiClient()));

    public async Task<McpClient> ClaudeAsync(AuthResponse person) => await OpenAsync(await ConnectClaudeAsync(person));

    /// <summary>A bare call to the connector's address with any key, for what it refuses.</summary>
    public async Task<HttpResponseMessage> CallWithAsync(string? key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""", Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("Accept", "application/json, text/event-stream");
        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {key}");
        }

        return await Client.SendAsync(request);
    }
}

public static class ConnectorCalls
{
    /// <summary>Calls a tool with <paramref name="input"/>'s properties as they are named.</summary>
    public static Task<CallToolResult> CallAsync(this McpClient app, string tool, object? input = null)
        => app.CallToolAsync(tool, JsonSerializer.SerializeToElement(input ?? new { }).EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value)).AsTask();

    public static string Text(this CallToolResult result) => string.Join("\n", result.Content.OfType<TextContentBlock>().Select(c => c.Text));

    /// <summary>What a tool found or did, read as the AI reads it.</summary>
    public static JsonNode Data(this CallToolResult result)
    {
        (result.IsError ?? false).ShouldBeFalse(result.Text());
        return JsonNode.Parse(((TextContentBlock)result.Content[0]).Text)!;
    }

    public static string Refused(this CallToolResult result)
    {
        result.IsError.ShouldBe(true, result.Text());
        return result.Text();
    }

    /// <summary>The card a result carries.</summary>
    public static JsonNode Card(this CallToolResult result)
    {
        (result.IsError ?? false).ShouldBeFalse(result.Text());
        return JsonNode.Parse(result.StructuredContent!.Value.GetRawText())!;
    }

    /// <summary>The code only the card gets.</summary>
    public static string? Code(this CallToolResult result) => result.Meta?["hourline/confirm"]?.GetValue<string>();
}
