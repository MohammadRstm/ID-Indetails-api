using System.Text.Json;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using ID_Indetails.api.Business.Proton;
using ID_Indetails.api.Business.Research;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Services.Research.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Research.Implementation;

/// <summary>
/// <see cref="IResearchClaude"/> over the Anthropic SDK. Nothing a model says or a page holds is logged: only the kind of
/// failure.
/// </summary>
public sealed class ResearchClaudeClient(
    IResearchAnthropicClients clients,
    IResearchSpending spending,
    IOptions<ResearchOptions> options,
    ILogger<ResearchClaudeClient> logger) : IResearchClaude
{
    private const string UnavailableMessage = "The research provider isn't answering. Try again later.";

    public async Task<JsonElement?> StructuredAsync(
        ResearchBudget budget, ResearchClaudeCall call, string system, string user, JsonElement schema,
        CancellationToken cancellationToken = default)
    {
        var request = new MessageCreateParams
        {
            Model = call.Model,
            MaxTokens = call.MaxTokens,
            System = system,
            Messages = [new MessageParam { Role = Role.User, Content = user }],
            OutputConfig = new OutputConfig { Effort = EffortOf(call), Format = new JsonOutputFormat { Schema = Dictionary(schema) } },
        };
        var (response, _, _, _) = await SendAsync(budget, call, request, cancellationToken);

        var text = string.Concat(response.Content.Select(b => b.TryPickText(out var t) ? t.Text : ""));
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            logger.LogWarning("A research reply ({Purpose}) wasn't JSON.", call.Purpose);
            return null;
        }
    }

    public async Task<ResearchLoopResult> RunUntilRecordedAsync(
        ResearchBudget budget, ResearchClaudeCall call, string system, string user, ResearchWebTools tools, ResearchRecordingTool record,
        int maxRoundTrips, CancellationToken cancellationToken = default)
    {
        var messages = new List<MessageParam> { new() { Role = Role.User, Content = user } };
        var first = new MessageCreateParams
        {
            Model = call.Model,
            MaxTokens = call.MaxTokens,
            System = system,
            Messages = messages,
            Tools = Tools(tools, record),
            OutputConfig = new OutputConfig { Effort = EffortOf(call) },
        };
        var pages = new List<ResearchFetchedPage>();
        var (cost, searches, fetches) = (0m, 0, 0);
        for (var trip = 1; trip <= maxRoundTrips; trip++)
        {
            var (response, tripUsd, tripSearches, tripFetches) = await SendAsync(budget, call, first with { Messages = [.. messages] }, cancellationToken);
            cost += tripUsd;
            searches += tripSearches;
            fetches += tripFetches;
            pages.AddRange(response.Content.Select(FetchedPage).OfType<ResearchFetchedPage>());

            foreach (var block in response.Content)
            {
                if (block.TryPickToolUse(out var toolUse) && toolUse.Name == record.Name)
                {
                    return new ResearchLoopResult(
                        JsonSerializer.SerializeToElement(toolUse.Input), pages, trip, searches, fetches, cost, null);
                }
            }

            if (response.StopReason != StopReason.PauseTurn)
            {
                return new ResearchLoopResult(
                    null, pages, trip, searches, fetches, cost, $"ended ({response.StopReason?.Raw()}) without recording");
            }

            messages.Add(new MessageParam { Role = Role.Assistant, Content = Echo(response) });
        }

        return new ResearchLoopResult(null, pages, maxRoundTrips, searches, fetches, cost, "ran out of round trips");
    }

    /// <summary>One round trip: room held first, the call made, its real cost recorded.</summary>
    private async Task<(Message Response, decimal Usd, int Searches, int Fetches)> SendAsync(ResearchBudget budget, ResearchClaudeCall call, MessageCreateParams request, CancellationToken cancellationToken)
    {
        if (!clients.IsConfigured(budget.Service))
        {
            throw new ServiceUnavailableException(ErrorCodes.ResearchNotConfigured, "This research service has no Anthropic key on the server.");
        }

        if (options.Value.Prices.For(call.Model) is null)
        {
            throw new InvalidOperationException($"Research:Prices:Models has no price for {call.Model}.");
        }

        using var hold = await spending.HoldAsync(budget, call.EstimateUsd, cancellationToken);
        Message response;
        try
        {
            response = await clients.For(budget.Service).Messages.Create(request, cancellationToken);
        }
        catch (Exception exception) when (Refused(exception) is { } status)
        {
            logger.LogWarning("Anthropic refused a research call ({Purpose}): {Status}.", call.Purpose, status);
            throw new ResearchRefusedException(ResearchProvider.Anthropic, status);
        }
        catch (Exception exception) when (exception is AnthropicException or HttpRequestException
                                              || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning("A research call to Anthropic failed ({Purpose}): {Reason}.", call.Purpose, exception.GetType().Name);
            throw new ServiceUnavailableException(ErrorCodes.ResearchUnavailable, UnavailableMessage, exception);
        }

        var usage = response.Usage;
        var searches = ToInt(usage.ServerToolUse?.WebSearchRequests ?? 0);
        var fetches = ToInt(usage.ServerToolUse?.WebFetchRequests ?? 0);
        var tokens = new ProtonTokens(
            ToInt(usage.InputTokens), ToInt(usage.OutputTokens), ToInt(usage.CacheReadInputTokens ?? 0), ToInt(usage.CacheCreationInputTokens ?? 0));
        var usd = ResearchPricing.ClaudeCost(tokens, options.Value.Prices.For(call.Model)!, searches, options.Value.Prices.WebSearchUsd);
        await spending.RecordAsync(hold, new ResearchCostEntry(
            ResearchProvider.Anthropic, call.Purpose, call.Model, usd, Estimated: false,
            InputTokens: tokens.Input,
            OutputTokens: tokens.Output,
            CacheReadTokens: tokens.CacheRead,
            CacheWriteTokens: tokens.CacheWrite,
            WebSearches: searches,
            WebFetches: fetches), cancellationToken);
        return (response, usd, searches, fetches);
    }

    /// <summary>A refusal that retrying won't fix: any 4xx but a rate limit.</summary>
    private static int? Refused(Exception exception)
        => exception is Anthropic4xxException refused and not AnthropicRateLimitException ? (int)refused.StatusCode : null;

    private static List<ToolUnion> Tools(ResearchWebTools tools, ResearchRecordingTool record)
    {
        var list = new List<ToolUnion>();
        var blocked = tools.BlockedDomains.Count > 0 ? tools.BlockedDomains.ToList() : null;
        if (tools.MaxSearches > 0)
        {
            // No user location: the provider refuses several of the markets, and the prompt names the market instead.
            list.Add(new ToolUnion(new WebSearchTool20260318 { MaxUses = tools.MaxSearches, BlockedDomains = blocked }));
        }

        if (tools.MaxFetches > 0)
        {
            list.Add(new ToolUnion(new WebFetchTool20260318
            {
                MaxUses = tools.MaxFetches,
                MaxContentTokens = tools.MaxFetchTokens,
                BlockedDomains = blocked,
            }));
        }

        list.Add(new Tool
        {
            Name = record.Name,
            Description = record.Description,
            InputSchema = InputSchema.FromRawUnchecked(Dictionary(record.Schema)),
            Strict = true,
        });
        return list;
    }

    /// <summary>
    /// A web fetch result, read from the block's own JSON: the page's text when it came as text, nothing for a PDF
    /// (whose text isn't returned) or a failed fetch.
    /// </summary>
    private static ResearchFetchedPage? FetchedPage(ContentBlock block)
    {
        if (!block.TryPickWebFetchToolResult(out _)) return null;
        var json = block.Json;
        if (!json.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Object) return null;
        var url = Str(content, "url");
        if (Str(content, "type") != "web_fetch_result")
        {
            return new ResearchFetchedPage(url, null, Failed: true);
        }

        var text = content.TryGetProperty("content", out var document)
                   && document.TryGetProperty("source", out var source)
                   && Str(source, "type") == "text"
            ? Str(source, "data")
            : null;
        return new ResearchFetchedPage(url, text, Failed: false);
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

    private static Effort? EffortOf(ResearchClaudeCall call)
        => call.Effort is null ? null : Enum.Parse<Effort>(call.Effort, ignoreCase: true);

    private static Dictionary<string, JsonElement> Dictionary(JsonElement schema)
        => schema.Deserialize<Dictionary<string, JsonElement>>()!;

    private static string Str(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";

    private static int ToInt(long value) => (int)Math.Min(value, int.MaxValue);
}
