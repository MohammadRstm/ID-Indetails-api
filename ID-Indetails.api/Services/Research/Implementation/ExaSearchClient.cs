using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Services.Research.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Research.Implementation;

/// <summary>
/// <see cref="IExaClient"/> over plain HTTP (exa.ai/docs, read 7 December 2026). The key goes in the <c>x-api-key</c>
/// header and nothing about requests is logged by the client factory, nor here beyond the status of a failure.
/// </summary>
public sealed class ExaSearchClient(
    HttpClient http, IResearchSpending spending, IOptions<ResearchOptions> options, ILogger<ExaSearchClient> logger) : IExaClient
{
    private const string UnavailableMessage = "The search provider isn't answering. Try again later.";

    public async Task<IReadOnlyList<ExaResult>> SearchAsync(
        ResearchBudget budget, string purpose, ExaSearchRequest request, CancellationToken cancellationToken = default)
    {
        var exa = options.Value.Exa;
        if (!exa.Enabled || string.IsNullOrWhiteSpace(exa.ApiKey))
        {
            throw new ServiceUnavailableException(ErrorCodes.ResearchNotConfigured, "Exa has no key on the server.");
        }

        using var hold = await spending.HoldAsync(budget, options.Value.Prices.ExaSearchUsd, cancellationToken);
        var answer = await SendAsync(exa, Body(request), cancellationToken);
        var reported = CostOf(answer);
        await spending.RecordAsync(hold, new ResearchCostEntry(
            ResearchProvider.Exa, purpose, null, reported ?? options.Value.Prices.ExaSearchUsd, Estimated: reported is null, Units: 1),
            cancellationToken);
        return Results(answer);
    }

    private static Dictionary<string, object> Body(ExaSearchRequest request)
    {
        var contents = new Dictionary<string, object> { ["text"] = new { maxCharacters = request.TextMaxCharacters } };
        if (!string.IsNullOrWhiteSpace(request.HighlightsQuery))
        {
            contents["highlights"] = new { query = request.HighlightsQuery, maxCharacters = 600 };
        }

        var body = new Dictionary<string, object>
        {
            ["query"] = request.Query,
            ["type"] = "auto",
            ["numResults"] = request.NumResults,
            ["contents"] = contents,
        };
        if (request.PublishedSince is { } since)
        {
            body["startPublishedDate"] = since.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "T00:00:00.000Z";
        }

        if (!string.IsNullOrWhiteSpace(request.UserLocation))
        {
            body["userLocation"] = request.UserLocation;
        }

        return body;
    }

    private async Task<JsonElement> SendAsync(ExaOptions exa, object body, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(exa.BaseUrl.TrimEnd('/') + "/"), "search"));
            message.Headers.Add("x-api-key", exa.ApiKey);
            message.Content = JsonContent.Create(body);
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(exa.TimeoutSeconds));
                using var response = await http.SendAsync(message, timeout.Token);
                if (response.IsSuccessStatusCode)
                {
                    await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
                    using var document = await JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token);
                    return document.RootElement.Clone();
                }

                var status = (int)response.StatusCode;
                var transient = response.StatusCode is HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError;
                if (!transient)
                {
                    // 401 for a bad key, 402 when the account's spending limit is reached
                    logger.LogWarning("Exa refused a search: {Status}.", status);
                    throw new ResearchRefusedException(ResearchProvider.Exa, status);
                }

                if (attempt == 2)
                {
                    logger.LogWarning("Exa is failing or limiting searches: {Status}.", status);
                    throw new ServiceUnavailableException(ErrorCodes.ResearchUnavailable, UnavailableMessage);
                }
            }
            catch (Exception exception) when (exception is HttpRequestException or JsonException
                                                  || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                logger.LogWarning("Exa couldn't be reached or gave an answer that isn't JSON: {Reason}.", exception.GetType().Name);
                throw new ServiceUnavailableException(ErrorCodes.ResearchUnavailable, UnavailableMessage, exception);
            }

            await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
        }
    }

    /// <summary>The cost Exa reports on a response (<c>costDollars.total</c>), or null when it reports none.</summary>
    internal static decimal? CostOf(JsonElement answer)
        => answer.TryGetProperty("costDollars", out var cost) && cost.ValueKind == JsonValueKind.Object
           && cost.TryGetProperty("total", out var total) && total.ValueKind == JsonValueKind.Number
           && total.TryGetDecimal(out var usd) && usd >= 0
            ? usd
            : null;

    private static List<ExaResult> Results(JsonElement answer)
    {
        if (!answer.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array) return [];
        return results.EnumerateArray()
            .Where(r => r.ValueKind == JsonValueKind.Object)
            .Select(r => new ExaResult(
                Str(r, "url"),
                Str(r, "title"),
                Str(r, "publishedDate") is { Length: > 0 } date ? date : null,
                Str(r, "text"),
                r.TryGetProperty("highlights", out var h) && h.ValueKind == JsonValueKind.Array
                    ? string.Join(" … ", h.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()))
                    : ""))
            .Where(r => r.Url.Length > 0)
            .ToList();
    }

    private static string Str(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";
}
