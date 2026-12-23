using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;

namespace TalentSearchPilot;

/// <summary>The pilot's Anthropic calls: a tool loop that ends on one recording tool, and a structured reply with no tools.</summary>
public sealed class Claude(Settings settings, CostLedger ledger)
{
    private readonly AnthropicClient _client = Create(settings);

    private static AnthropicClient Create(Settings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.AnthropicApiKey))
        {
            throw new InvalidOperationException("TalentPilot:AnthropicApiKey is not set in the pilot's user secrets.");
        }

        return new AnthropicClient
        {
            ApiKey = settings.AnthropicApiKey,
            MaxRetries = 3,
            HttpClient = new HttpClient { Timeout = TimeSpan.FromMinutes(10) },
        };
    }

    public static Tool RecordingTool(string name, string description, object schema) => new()
    {
        Name = name,
        Description = description,
        InputSchema = InputSchema.FromRawUnchecked(Dictionary(schema)),
        Strict = true,
    };

    public static Dictionary<string, JsonElement> Dictionary(object schema) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(schema))!;

    /// <summary>
    /// Runs a conversation until the model calls <paramref name="recordTool"/> (its input is the answer), ends without
    /// it, or runs out of round trips. A paused turn (a long server-side search or fetch) is sent back as it came so the
    /// model carries on. Each round trip holds room under the cap first and records its actual cost. The text of every
    /// page web fetch read comes back too, so code can check quotes against it.
    /// </summary>
    public async Task<ToolLoopResult> RunUntilRecorded(
        MessageCreateParams first, string recordTool, int maxRoundTrips, decimal estimatePerTrip, decimal stopAboveUsd,
        string step, string item, CancellationToken ct)
    {
        var messages = new List<MessageParam>(first.Messages);
        var cost = 0m;
        var searches = 0L;
        var fetches = 0L;
        var raw = new List<string>();
        var pages = new List<FetchedPage>();
        for (var trip = 1; trip <= maxRoundTrips; trip++)
        {
            var request = first with { Messages = messages };
            Message response;
            using (var hold = ledger.Reserve(estimatePerTrip))
            {
                response = await _client.Messages.Create(request, ct);
                var u = response.Usage;
                var s = u.ServerToolUse?.WebSearchRequests ?? 0;
                var f = u.ServerToolUse?.WebFetchRequests ?? 0;
                var usd = Pricing.Claude(request.Model.Raw(), u.InputTokens, u.OutputTokens,
                    u.CacheReadInputTokens ?? 0, u.CacheCreationInputTokens ?? 0, s);
                hold.Commit(usd, step, item, note: $"trip {trip}, {s} searches, {f} fetches");
                cost += usd;
                searches += s;
                fetches += f;
            }

            raw.Add(response.ToString() ?? "");
            foreach (var block in response.Content)
            {
                if (block.TryPickToolUse(out var toolUse) && toolUse.Name == recordTool)
                {
                    return new ToolLoopResult(JsonSerializer.SerializeToElement(toolUse.Input), cost, searches, fetches, trip, raw, pages, null);
                }

                if (FetchedPage.From(block.Json) is { } page) pages.Add(page);
            }

            if (response.StopReason != StopReason.PauseTurn)
            {
                return new ToolLoopResult(null, cost, searches, fetches, trip, raw, pages, $"ended with {response.StopReason?.Raw()} without calling {recordTool}");
            }

            if (cost > stopAboveUsd)
            {
                return new ToolLoopResult(null, cost, searches, fetches, trip, raw, pages, $"stopped: cost ${cost:0.00} passed ${stopAboveUsd:0.00}");
            }

            messages.Add(new MessageParam { Role = Role.Assistant, Content = Echo(response) });
        }

        return new ToolLoopResult(null, cost, searches, fetches, maxRoundTrips, raw, pages, "ran out of round trips");
    }

    /// <summary>A structured JSON reply from one call with no tools, with its cost recorded.</summary>
    public async Task<(JsonElement Reply, decimal Usd)> Structured(
        string model, string system, List<ContentBlockParam> content, object schema, int maxTokens, decimal estimate,
        string step, string item, CancellationToken ct)
    {
        using var hold = ledger.Reserve(estimate);
        var response = await _client.Messages.Create(new MessageCreateParams
        {
            Model = model,
            MaxTokens = maxTokens,
            System = system,
            Messages = [new MessageParam { Role = Role.User, Content = content }],
            OutputConfig = new OutputConfig { Format = new JsonOutputFormat { Schema = Dictionary(schema) } },
        }, ct);
        var u = response.Usage;
        var usd = Pricing.Claude(model, u.InputTokens, u.OutputTokens, u.CacheReadInputTokens ?? 0, u.CacheCreationInputTokens ?? 0);
        hold.Commit(usd, step, item, note: model);

        var text = string.Concat(response.Content.Select(b => b.TryPickText(out var t) ? t.Text : ""));
        if (string.IsNullOrWhiteSpace(text))
        {
            // The model can answer with nothing (a refusal, for one): the call is paid for and recorded, the item is skipped.
            throw new EmptyReplyException(response.StopReason?.Raw() ?? "unknown");
        }

        using var document = JsonDocument.Parse(text);
        return (document.RootElement.Clone(), usd);
    }

    /// <summary>
    /// The response as the next request must repeat it, after a paused turn. Thinking, text and tool calls are rebuilt;
    /// the server's own blocks (searches, fetches) are sent back exactly as they came.
    /// </summary>
    private static List<ContentBlockParam> Echo(Message response)
    {
        var blocks = new List<ContentBlockParam>();
        foreach (var block in response.Content)
        {
            if (block.TryPickThinking(out var thinking))
                blocks.Add(new ThinkingBlockParam { Thinking = thinking.Thinking, Signature = thinking.Signature });
            else if (block.TryPickRedactedThinking(out var redacted))
                blocks.Add(new RedactedThinkingBlockParam { Data = redacted.Data });
            else if (block.TryPickText(out var text))
                blocks.Add(new TextBlockParam { Text = text.Text });
            else if (block.TryPickToolUse(out var toolUse))
                blocks.Add(new ToolUseBlockParam { ID = toolUse.ID, Name = toolUse.Name, Input = toolUse.Input });
            else
                blocks.Add(new ContentBlockParam(block.Json));
        }

        return blocks;
    }
}

/// <summary>A page web fetch read: its address, its text (empty for a PDF or an error) and when it was read.</summary>
public sealed record FetchedPage(string Url, string Text, string RetrievedAt, string? Error)
{
    /// <summary>Reads a web_fetch_tool_result block from the response; null for any other block.</summary>
    public static FetchedPage? From(JsonElement block)
    {
        if (block.ValueKind != JsonValueKind.Object || Str(block, "type") != "web_fetch_tool_result") return null;
        if (!block.TryGetProperty("content", out var result) || result.ValueKind != JsonValueKind.Object) return null;
        if (Str(result, "type") != "web_fetch_result")
        {
            return new FetchedPage(Str(result, "url"), "", "", Str(result, "error_code") is { Length: > 0 } code ? code : "fetch error");
        }

        var text = "";
        if (result.TryGetProperty("content", out var document) && document.TryGetProperty("source", out var source)
            && Str(source, "type") == "text")
        {
            text = Str(source, "data");
        }

        return new FetchedPage(Str(result, "url"), text, Str(result, "retrieved_at"), null);
    }

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
}

public sealed class EmptyReplyException(string stopReason) : Exception($"the model returned no text (stop reason: {stopReason})")
{
    public string StopReason { get; } = stopReason;
}

public sealed record ToolLoopResult(
    JsonElement? Recorded, decimal Usd, long Searches, long Fetches, int Trips, List<string> Raw, List<FetchedPage> Pages, string? Problem);
