using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace LeadSearchPilot;

/// <summary>
/// Exa's Search, Agent and Websets APIs over plain HTTP, as documented at exa.ai/docs (read 7 December 2026).
/// Responses are returned whole so the caller can keep the raw copy locally; nothing here stores anything.
/// </summary>
public sealed class ExaClient : IDisposable
{
    private readonly HttpClient _http;

    public ExaClient(string baseUrl, string apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException("Pilot:ExaApiKey is not set in the pilot's user secrets.");
        }

        _http = new HttpClient { BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/"), Timeout = TimeSpan.FromMinutes(3) };
        _http.DefaultRequestHeaders.Add("x-api-key", apiKey);
    }

    public Task<JsonElement> Search(object body, CancellationToken ct) => Send(HttpMethod.Post, "search", body, ct, retry: true);

    // A create is never retried: one that timed out or failed on our side may still have started a paid run on Exa's.
    public Task<JsonElement> CreateAgentRun(object body, CancellationToken ct) => Send(HttpMethod.Post, "agent/runs", body, ct, retry: false);

    public Task<JsonElement> GetAgentRun(string id, CancellationToken ct) => Send(HttpMethod.Get, $"agent/runs/{Uri.EscapeDataString(id)}", null, ct, retry: true);

    public Task<JsonElement> CreateWebset(object body, CancellationToken ct) => Send(HttpMethod.Post, "websets/v0/websets", body, ct, retry: false);

    public Task<JsonElement> GetWebset(string id, CancellationToken ct) => Send(HttpMethod.Get, $"websets/v0/websets/{Uri.EscapeDataString(id)}", null, ct, retry: true);

    /// <summary>Stops a Webset's running searches, so a Webset left behind by a timeout stops spending.</summary>
    public Task<JsonElement> CancelWebset(string id, CancellationToken ct) => Send(HttpMethod.Post, $"websets/v0/websets/{Uri.EscapeDataString(id)}/cancel", null, ct, retry: true);

    public Task<JsonElement> ListWebsetItems(string id, string? cursor, CancellationToken ct) =>
        Send(HttpMethod.Get, $"websets/v0/websets/{Uri.EscapeDataString(id)}/items?limit=100"
            + (cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor)), null, ct, retry: true);

    /// <summary>The cost Exa reports on a response (<c>costDollars.total</c>), or null when it reports none.</summary>
    public static decimal? CostOf(JsonElement response) =>
        response.TryGetProperty("costDollars", out var cost) && cost.ValueKind == JsonValueKind.Object
            && cost.TryGetProperty("total", out var total) && total.ValueKind == JsonValueKind.Number
            ? total.GetDecimal()
            : null;

    private async Task<JsonElement> Send(HttpMethod method, string path, object? body, CancellationToken ct, bool retry)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var request = new HttpRequestMessage(method, path);
            if (body is not null) request.Content = JsonContent.Create(body, options: Json.Options);
            using var response = await _http.SendAsync(request, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            if (response.IsSuccessStatusCode)
            {
                using var document = JsonDocument.Parse(text);
                return document.RootElement.Clone();
            }

            var transient = response.StatusCode is HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError;
            if (!retry || !transient || attempt == 3)
            {
                // 402 is Exa's answer when the key's spending limit is reached.
                throw new ExaException((int)response.StatusCode, Trim(text));
            }

            await Task.Delay(TimeSpan.FromSeconds(5 * attempt), ct);
        }
    }

    private static string Trim(string text) => text.Length > 500 ? text[..500] : text;

    public void Dispose() => _http.Dispose();
}

public sealed class ExaException(int status, string body) : Exception($"Exa returned {status}: {body}")
{
    public int Status { get; } = status;
}
