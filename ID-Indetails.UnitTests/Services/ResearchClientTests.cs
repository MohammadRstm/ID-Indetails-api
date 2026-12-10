using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Anthropic;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Services.Research.Abstraction;
using ID_Indetails.api.Services.Research.Implementation;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shouldly;

namespace ID_Indetails.UnitTests.Services;

public class ResearchClientTests
{
    private static readonly ResearchBudget Budget = new(ResearchService.LeadSearch, 7, [new ResearchCap(ResearchCapScope.Search, 10m)]);

    private static readonly ResearchOptions Settings = new()
    {
        Exa = new ExaOptions { Enabled = true, ApiKey = "exa-key", BaseUrl = "https://api.exa.test" },
        AnthropicKeys = new ResearchAnthropicKeys { LeadSearch = "anthropic-key" },
        Prices = new ResearchPrices
        {
            Models = new Dictionary<string, ResearchModelPrice>
            {
                ["claude-opus-5-5"] = new() { InputPerMillion = 4m, OutputPerMillion = 20m, CacheReadPerMillion = 0.4m, CacheWritePerMillion = 5m },
            },
            WebSearchUsd = 0.01m,
            ExaSearchUsd = 0.007m,
        },
    };

    /// <summary>Answers each request with the next scripted reply and keeps every request's body.</summary>
    private sealed class Provider(params (HttpStatusCode Status, string Body)[] replies) : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode Status, string Body)> _replies = new(replies);

        public List<HttpRequestMessage> Asked { get; } = [];

        public List<string> Bodies { get; } = [];

        public bool Unreachable { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request);
            Bodies.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken));
            if (Unreachable) throw new HttpRequestException("No route to host.");
            var (status, body) = _replies.Dequeue();
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    /// <summary>A ledger that allows every hold (unless told not to) and keeps what was recorded.</summary>
    private sealed class Ledger : IResearchSpending
    {
        public List<(ResearchHold Hold, ResearchCostEntry Cost)> Recorded { get; } = [];

        public List<ResearchHold> Holds { get; } = [];

        public ResearchCapScope? Refuse { get; init; }

        public Task<ResearchHold> HoldAsync(ResearchBudget budget, decimal estimateUsd, CancellationToken cancellationToken = default)
        {
            if (Refuse is { } scope) throw new ResearchCapReachedException(scope, 10m);
            var hold = new ResearchHold(budget, estimateUsd, _ => { });
            Holds.Add(hold);
            return Task.FromResult(hold);
        }

        public Task RecordAsync(ResearchHold hold, ResearchCostEntry cost, CancellationToken cancellationToken = default)
        {
            Recorded.Add((hold, cost));
            return Task.CompletedTask;
        }

        public Task<decimal> SpentThisMonthAsync(ResearchService service, CancellationToken cancellationToken = default) => Task.FromResult(0m);

        public Task<decimal> SpentOnSearchAsync(ResearchService service, long searchId, CancellationToken cancellationToken = default) => Task.FromResult(0m);
    }

    private sealed class Clients(HttpMessageHandler handler, bool configured = true) : IResearchAnthropicClients
    {
        public bool IsConfigured(ResearchService service) => configured;

        public IAnthropicClient For(ResearchService service)
            => new AnthropicClient { ApiKey = "anthropic-key", HttpClient = new HttpClient(handler), MaxRetries = 0 };
    }

    private static ExaSearchClient Exa(Provider provider, Ledger ledger, ResearchOptions? settings = null)
        => new(new HttpClient(provider), ledger, Options.Create(settings ?? Settings), NullLogger<ExaSearchClient>.Instance);

    private static ResearchClaudeClient Claude(Provider provider, Ledger ledger, bool configured = true)
        => new(new Clients(provider, configured), ledger, Options.Create(Settings), NullLogger<ResearchClaudeClient>.Instance);

    private static readonly ExaSearchRequest Search = new("Ghana tender architectural consultancy", 10, new DateOnly(2025, 12, 1), "GH", "Ghana tender", 4000);

    private const string ExaAnswer = """
        {
          "results": [
            { "url": "https://example.gov.gh/tender/12", "title": "Tender 12", "publishedDate": "2026-11-02T00:00:00.000Z",
              "text": "Invitation for tenders", "highlights": ["design of a school", "deadline 15 January"] },
            { "url": "", "title": "no address" }
          ],
          "costDollars": { "total": 0.012 }
        }
        """;

    [Fact]
    public async Task An_exa_search_sends_the_key_in_a_header_and_the_query_with_its_window_and_market()
    {
        var provider = new Provider((HttpStatusCode.OK, ExaAnswer));

        await Exa(provider, new Ledger()).SearchAsync(Budget, "exa_search", Search);

        var asked = provider.Asked.ShouldHaveSingleItem();
        asked.RequestUri!.AbsoluteUri.ShouldBe("https://api.exa.test/search");
        asked.Headers.GetValues("x-api-key").ShouldBe(["exa-key"]);
        var body = JsonNode.Parse(provider.Bodies[0])!;
        body["query"]!.GetValue<string>().ShouldBe("Ghana tender architectural consultancy");
        body["userLocation"]!.GetValue<string>().ShouldBe("GH");
        body["startPublishedDate"]!.GetValue<string>().ShouldBe("2025-12-01T00:00:00.000Z");
        body["numResults"]!.GetValue<int>().ShouldBe(10);
        body["contents"]!["highlights"]!["query"]!.GetValue<string>().ShouldBe("Ghana tender");
    }

    [Fact]
    public async Task An_exa_search_returns_its_pages_and_records_the_cost_exa_reports()
    {
        var ledger = new Ledger();

        var results = await Exa(new Provider((HttpStatusCode.OK, ExaAnswer)), ledger).SearchAsync(Budget, "exa_search", Search);

        var page = results.ShouldHaveSingleItem();
        page.Url.ShouldBe("https://example.gov.gh/tender/12");
        page.Highlights.ShouldBe("design of a school … deadline 15 January");
        var (hold, cost) = ledger.Recorded.ShouldHaveSingleItem();
        hold.Amount.ShouldBe(0.007m);
        cost.Provider.ShouldBe(ResearchProvider.Exa);
        cost.CostUsd.ShouldBe(0.012m);
        cost.Estimated.ShouldBeFalse();
        cost.Units.ShouldBe(1);
    }

    [Fact]
    public async Task An_exa_search_without_a_reported_cost_is_recorded_at_the_configured_price()
    {
        var ledger = new Ledger();

        await Exa(new Provider((HttpStatusCode.OK, """{"results":[]}""")), ledger).SearchAsync(Budget, "exa_search", Search);

        var (_, cost) = ledger.Recorded.ShouldHaveSingleItem();
        cost.CostUsd.ShouldBe(0.007m);
        cost.Estimated.ShouldBeTrue();
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.PaymentRequired)]
    public async Task Exa_refusing_a_search_is_a_refusal_and_nothing_is_recorded(HttpStatusCode status)
    {
        var ledger = new Ledger();

        var refused = await Should.ThrowAsync<ResearchRefusedException>(
            () => Exa(new Provider((status, """{"error":"no"}""")), ledger).SearchAsync(Budget, "exa_search", Search));

        refused.Provider.ShouldBe(ResearchProvider.Exa);
        refused.Status.ShouldBe((int)status);
        ledger.Recorded.ShouldBeEmpty();
    }

    [Fact]
    public async Task Exa_failing_twice_is_unavailable()
    {
        var provider = new Provider((HttpStatusCode.InternalServerError, "{}"), (HttpStatusCode.BadGateway, "{}"));

        var failed = await Should.ThrowAsync<ServiceUnavailableException>(() => Exa(provider, new Ledger()).SearchAsync(Budget, "exa_search", Search));

        failed.Code.ShouldBe(ErrorCodes.ResearchUnavailable);
        provider.Asked.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Exa_unreachable_is_unavailable()
        => (await Should.ThrowAsync<ServiceUnavailableException>(
                () => Exa(new Provider { Unreachable = true }, new Ledger()).SearchAsync(Budget, "exa_search", Search)))
            .Code.ShouldBe(ErrorCodes.ResearchUnavailable);

    [Fact]
    public async Task Exa_without_a_key_is_never_called()
    {
        var provider = new Provider();
        var off = new ResearchOptions { Exa = new ExaOptions { Enabled = false }, Prices = Settings.Prices };

        (await Should.ThrowAsync<ServiceUnavailableException>(() => Exa(provider, new Ledger(), off).SearchAsync(Budget, "exa_search", Search)))
            .Code.ShouldBe(ErrorCodes.ResearchNotConfigured);
        provider.Asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_search_past_its_cap_is_never_sent()
    {
        var provider = new Provider();

        await Should.ThrowAsync<ResearchCapReachedException>(
            () => Exa(provider, new Ledger { Refuse = ResearchCapScope.Month }).SearchAsync(Budget, "exa_search", Search));

        provider.Asked.ShouldBeEmpty();
    }

    private static readonly ResearchClaudeCall Check = new("check", "claude-opus-5-5", 8000, 0.14m, "medium");

    private static readonly ResearchWebTools FetchOnly = new(MaxSearches: 0, MaxFetches: 2, MaxFetchTokens: 8000, BlockedDomains: ["linkedin.com"]);

    private static readonly ResearchRecordingTool Record = new(
        "record_verification", "Record the check, once, at the end.",
        JsonSerializer.SerializeToElement(new
        {
            type = "object",
            additionalProperties = false,
            required = new[] { "label" },
            properties = new { label = new { type = "string" } },
        }));

    private static string Message(string stopReason, object[] content, int searches = 0, int fetches = 0) => JsonSerializer.Serialize(new
    {
        id = "msg_" + Guid.NewGuid().ToString("N")[..12],
        type = "message",
        role = "assistant",
        model = "claude-opus-5-5",
        content,
        stop_reason = stopReason,
        stop_sequence = (string?)null,
        usage = new
        {
            input_tokens = 10_000,
            output_tokens = 1_000,
            cache_creation_input_tokens = 0,
            cache_read_input_tokens = 0,
            server_tool_use = new { web_search_requests = searches, web_fetch_requests = fetches },
        },
    });

    private static object FetchUse(string url) => new { type = "server_tool_use", id = "srvtoolu_1", name = "web_fetch", input = new { url } };

    private static object FetchResult(string url, string text) => new
    {
        type = "web_fetch_tool_result",
        tool_use_id = "srvtoolu_1",
        content = new
        {
            type = "web_fetch_result",
            url,
            retrieved_at = "2026-12-08T10:00:00Z",
            content = new { type = "document", source = new { type = "text", media_type = "text/plain", data = text }, title = "Tender" },
        },
    };

    [Fact]
    public async Task A_paused_turn_is_sent_back_and_the_loop_ends_on_the_recording_tool_with_the_pages_it_read()
    {
        const string url = "https://example.gov.gh/tender/12";
        var provider = new Provider(
            (HttpStatusCode.OK, Message("pause_turn", [FetchUse(url), FetchResult(url, "The Ministry invites tenders for a school.")], fetches: 1)),
            (HttpStatusCode.OK, Message("tool_use", [new { type = "tool_use", id = "toolu_1", name = "record_verification", input = new { label = "qualified_explicit" } }])));
        var ledger = new Ledger();

        var result = await Claude(provider, ledger).RunUntilRecordedAsync(Budget, Check, "system", "user", FetchOnly, Record, maxRoundTrips: 3);

        result.Problem.ShouldBeNull();
        result.Recorded!.Value.GetProperty("label").GetString().ShouldBe("qualified_explicit");
        result.Trips.ShouldBe(2);
        var page = result.Pages.ShouldHaveSingleItem();
        page.Url.ShouldBe(url);
        page.Text.ShouldBe("The Ministry invites tenders for a school.");
        page.Failed.ShouldBeFalse();
        // the second request repeats the paused turn as it came
        var second = JsonNode.Parse(provider.Bodies[1])!["messages"]!.AsArray();
        second.Count.ShouldBe(2);
        second[1]!["role"]!.GetValue<string>().ShouldBe("assistant");
        second[1]!["content"]!.AsArray().Select(b => b!["type"]!.GetValue<string>()).ShouldBe(["server_tool_use", "web_fetch_tool_result"]);
        // each trip held its room and recorded its cost: 10,000 in at $4/M + 1,000 out at $20/M
        ledger.Recorded.Count.ShouldBe(2);
        ledger.Recorded.ShouldAllBe(r => r.Hold.Amount == 0.14m && r.Cost.CostUsd == 0.06m && r.Cost.Provider == ResearchProvider.Anthropic);
        result.CostUsd.ShouldBe(0.12m);
        result.WebFetches.ShouldBe(1);
    }

    [Fact]
    public async Task The_loop_offers_only_web_fetch_and_the_recording_tool_and_blocks_unreadable_sites()
    {
        var provider = new Provider(
            (HttpStatusCode.OK, Message("tool_use", [new { type = "tool_use", id = "toolu_1", name = "record_verification", input = new { label = "irrelevant" } }])));

        await Claude(provider, new Ledger()).RunUntilRecordedAsync(Budget, Check, "system", "user", FetchOnly, Record, maxRoundTrips: 3);

        var tools = JsonNode.Parse(provider.Bodies[0])!["tools"]!.AsArray();
        tools.Select(t => t!["name"]!.GetValue<string>()).ShouldBe(["web_fetch", "record_verification"]);
        tools[0]!["blocked_domains"]!.AsArray().Select(d => d!.GetValue<string>()).ShouldBe(["linkedin.com"]);
        tools[1]!["strict"]!.GetValue<bool>().ShouldBeTrue();
        provider.Asked[0].Headers.GetValues("x-api-key").ShouldBe(["anthropic-key"]);
    }

    [Fact]
    public async Task A_web_search_adds_its_fee_to_the_trip()
    {
        var ledger = new Ledger();
        var provider = new Provider(
            (HttpStatusCode.OK, Message("end_turn", [new { type = "text", text = "Nothing found." }], searches: 3)));

        var result = await Claude(provider, ledger).RunUntilRecordedAsync(
            Budget, Check, "system", "user", FetchOnly with { MaxSearches = 3 }, Record, maxRoundTrips: 3);

        result.Recorded.ShouldBeNull();
        result.Problem.ShouldNotBeNull();
        ledger.Recorded.ShouldHaveSingleItem().Cost.CostUsd.ShouldBe(0.09m);
        ledger.Recorded[0].Cost.WebSearches.ShouldBe(3);
    }

    [Fact]
    public async Task A_structured_reply_is_parsed_and_an_empty_one_is_null()
    {
        var schema = JsonSerializer.SerializeToElement(new { type = "object" });
        var provider = new Provider(
            (HttpStatusCode.OK, Message("end_turn", [new { type = "text", text = """{"fit":7}""" }])),
            (HttpStatusCode.OK, Message("end_turn", [new { type = "text", text = "" }])));
        var claude = Claude(provider, new Ledger());

        (await claude.StructuredAsync(Budget, Check, "system", "user", schema))!.Value.GetProperty("fit").GetInt32().ShouldBe(7);
        (await claude.StructuredAsync(Budget, Check, "system", "user", schema)).ShouldBeNull();
    }

    [Fact]
    public async Task Anthropic_refusing_the_key_is_a_refusal_and_nothing_is_recorded()
    {
        var ledger = new Ledger();
        var provider = new Provider((HttpStatusCode.Unauthorized, """{"type":"error","error":{"type":"authentication_error","message":"bad key"}}"""));

        var refused = await Should.ThrowAsync<ResearchRefusedException>(
            () => Claude(provider, ledger).RunUntilRecordedAsync(Budget, Check, "system", "user", FetchOnly, Record, maxRoundTrips: 3));

        refused.Provider.ShouldBe(ResearchProvider.Anthropic);
        refused.Status.ShouldBe(401);
        ledger.Recorded.ShouldBeEmpty();
    }

    [Fact]
    public async Task Anthropic_failing_is_unavailable()
    {
        var provider = new Provider((HttpStatusCode.InternalServerError, """{"type":"error","error":{"type":"api_error","message":"boom"}}"""));

        (await Should.ThrowAsync<ServiceUnavailableException>(
                () => Claude(provider, new Ledger()).RunUntilRecordedAsync(Budget, Check, "system", "user", FetchOnly, Record, maxRoundTrips: 3)))
            .Code.ShouldBe(ErrorCodes.ResearchUnavailable);
    }

    [Fact]
    public async Task A_service_without_its_anthropic_key_is_never_called()
    {
        var provider = new Provider();

        (await Should.ThrowAsync<ServiceUnavailableException>(
                () => Claude(provider, new Ledger(), configured: false).RunUntilRecordedAsync(Budget, Check, "system", "user", FetchOnly, Record, 3)))
            .Code.ShouldBe(ErrorCodes.ResearchNotConfigured);
        provider.Asked.ShouldBeEmpty();
    }

    [Fact]
    public void Holds_are_counted_per_service_and_per_search_and_let_go_once()
    {
        var holds = new ResearchBudgetHolds();
        var one = holds.Add(Budget, 1m);
        holds.Add(Budget with { SearchId = 8 }, 2m);

        holds.Held(ResearchService.LeadSearch).ShouldBe(3m);
        holds.Held(ResearchService.LeadSearch, 7).ShouldBe(1m);

        one.Dispose();
        one.Dispose();
        holds.Held(ResearchService.LeadSearch).ShouldBe(2m);
        holds.Held(ResearchService.LeadSearch, 7).ShouldBe(0m);
    }
}
