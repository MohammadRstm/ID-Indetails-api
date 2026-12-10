using System.Diagnostics;
using System.Text.Json;
using Anthropic.Models.Messages;

namespace LeadSearchPilot;

public sealed class RunContext
{
    public required PilotPaths Paths { get; init; }
    public required PilotSettings Settings { get; init; }
    public required QueryFile Queries { get; init; }
    public required Profile Profile { get; init; }
    public required CostLedger Ledger { get; init; }
    public required string RunName { get; init; }
    public bool DryRun { get; init; }
}

/// <summary>
/// Approaches A to D. Each gets the same objectives, profile and time window; each writes what it found to
/// runs/&lt;run&gt;/candidates-&lt;approach&gt;.jsonl and its raw responses under runs/&lt;run&gt;/raw/.
/// </summary>
public static class Approaches
{
    // ---------- A: Claude web search and web fetch ----------

    /// <summary>Platforms Anthropic's crawler may not reach: naming one in allowed_domains fails the whole request.</summary>
    public static readonly string[] ClaudeCannotReach = ["reddit.com"];

    /// <summary>The objectives A runs on: its subset when one is set (A costs too much to run on all 72).</summary>
    public static List<Objective> ObjectivesForA(ApproachASettings a, IEnumerable<Objective> objectives) =>
        a.Ids.Count == 0 ? objectives.ToList() : objectives.Where(o => a.Ids.Contains(o.Id)).ToList();

    public static List<string>? DomainsForA(Objective o) =>
        o.IsSocial ? o.Platforms!.Where(d => !ClaudeCannotReach.Contains(d)).ToList() : null;

    public static async Task RunA(RunContext ctx, IReadOnlyList<Objective> all, CancellationToken ct)
    {
        var a = ctx.Settings.ApproachA;
        var objectives = ObjectivesForA(a, all);
        if (ctx.DryRun)
        {
            foreach (var o in objectives)
            {
                DryRunWrite(ctx, "A", o.Id, new
                {
                    model = ctx.Settings.Models.Search,
                    effort = ctx.Settings.Models.Effort,
                    max_tokens = a.MaxTokens,
                    system = Prompts.SearchSystem(ctx.Profile),
                    user = Prompts.ObjectiveText(o, ctx.Queries, ctx.Profile) + "\n\n" + Prompts.ApproachAInstructions,
                    tools = new object[]
                    {
                        new { type = "web_search_20260318", max_uses = a.MaxSearches, allowed_domains = DomainsForA(o) },
                        new { type = "web_fetch_20260318", max_uses = a.MaxFetches, max_content_tokens = a.MaxFetchTokens, citations = new { enabled = true } },
                        new { name = "record_leads", strict = true, input_schema = Prompts.LeadListSchema() },
                    },
                });
            }

            return;
        }

        var claude = new Claude(ctx.Settings, ctx.Ledger);
        await ForEach(ctx, "A", objectives, o => o.Id, async (o, token) =>
        {
            var clock = Stopwatch.StartNew();
            var request = new MessageCreateParams
            {
                Model = ctx.Settings.Models.Search,
                MaxTokens = a.MaxTokens,
                System = Prompts.SearchSystem(ctx.Profile),
                Messages = [new MessageParam { Role = Role.User, Content = Prompts.ObjectiveText(o, ctx.Queries, ctx.Profile) + "\n\n" + Prompts.ApproachAInstructions }],
                Tools =
                [
                    // No user_location: the search provider refuses LB, CG and GH (46 of the 72 objectives), and the prompt
                    // already names each objective's market and city, so every market is searched the same way.
                    new ToolUnion(new WebSearchTool20260318
                    {
                        MaxUses = a.MaxSearches,
                        AllowedDomains = DomainsForA(o),
                    }),
                    new ToolUnion(new WebFetchTool20260318
                    {
                        MaxUses = a.MaxFetches,
                        MaxContentTokens = a.MaxFetchTokens,
                        Citations = new CitationsConfigParam { Enabled = true },
                    }),
                    Claude.RecordingTool("record_leads", "Record every lead found for this objective, once, at the end.", Prompts.LeadListSchema()),
                ],
                OutputConfig = new OutputConfig { Effort = Enum.Parse<Effort>(ctx.Settings.Models.Effort, ignoreCase: true) },
            };
            var result = await claude.RunUntilRecorded(request, "record_leads", a.MaxRoundTrips, Estimates.ApproachATrip,
                ctx.Settings.Caps.PerObjectiveUsdA, "A", "search", o.Id, token);
            File.WriteAllText(ctx.Paths.Raw(ctx.RunName, "A", o.Id + ".json"), "[" + string.Join(",\n", result.Raw) + "]");

            var leads = result.Recorded is { } recorded ? LeadsOf(recorded) : [];
            foreach (var lead in leads) JsonLines.Append(ctx.Paths.Candidates(ctx.RunName, "A"), ToCandidate("A", o.Id, lead));
            return new LogEntry
            {
                Approach = "A", Step = "search", ObjectiveId = o.Id, Ok = result.Problem is null, Ms = clock.ElapsedMilliseconds,
                Usd = result.Usd, Results = leads.Count, Error = result.Problem,
            };
        }, ct);
    }

    // ---------- B: Exa Search, then the shared triage reads what came back ----------

    public static async Task RunB(RunContext ctx, IReadOnlyList<Objective> objectives, CancellationToken ct)
    {
        var missing = objectives.Where(o => string.IsNullOrWhiteSpace(o.Rewrite)).Select(o => o.Id).ToList();
        if (missing.Count > 0 && !ctx.DryRun)
        {
            throw new InvalidOperationException($"Run `prepare` first: no rewrite yet for {string.Join(", ", missing)}.");
        }

        if (ctx.DryRun)
        {
            foreach (var o in objectives)
            {
                DryRunWrite(ctx, "B", o.Id, new[] { SearchBody(ctx, o, o.Text), SearchBody(ctx, o, o.Rewrite ?? "<rewrite written by `prepare`>") });
            }

            return;
        }

        using var exa = new ExaClient(ctx.Settings.ExaBaseUrl, ctx.Settings.ExaApiKey);
        await ForEach(ctx, "B", objectives, o => o.Id, async (o, token) =>
        {
            var clock = Stopwatch.StartNew();
            var usd = 0m;
            var found = 0;
            foreach (var (query, n) in new[] { (o.Text, 1), (o.Rewrite!, 2) })
            {
                JsonElement response;
                using (var hold = ctx.Ledger.Reserve(Provider.Exa, Estimates.ExaSearch * 2))
                {
                    response = await exa.Search(SearchBody(ctx, o, query), token);
                    var cost = ExaClient.CostOf(response);
                    hold.Commit(cost ?? Estimates.ExaSearch, "B", "search", o.Id, estimated: cost is null, note: $"query {n}");
                    usd += cost ?? Estimates.ExaSearch;
                }

                File.WriteAllText(ctx.Paths.Raw(ctx.RunName, "B", $"{o.Id}-{n}.json"), response.GetRawText());
                if (!response.TryGetProperty("results", out var results)) continue;
                foreach (var r in results.EnumerateArray())
                {
                    var highlights = r.TryGetProperty("highlights", out var h) && h.ValueKind == JsonValueKind.Array
                        ? string.Join(" … ", h.EnumerateArray().Select(x => x.GetString()))
                        : "";
                    var text = Str(r, "text");
                    JsonLines.Append(ctx.Paths.Candidates(ctx.RunName, "B"), new Candidate
                    {
                        Approach = "B", ObjectiveId = o.Id, Url = Str(r, "url"), Title = Str(r, "title"),
                        Snippet = Cut(highlights + (highlights.Length > 0 ? "\n" : "") + text, 1200),
                        ProviderDate = Str(r, "publishedDate") is { Length: > 0 } d ? d : null,
                    });
                    found++;
                }
            }

            return new LogEntry { Approach = "B", Step = "search", ObjectiveId = o.Id, Ok = true, Ms = clock.ElapsedMilliseconds, Usd = usd, Results = found };
        }, ct);
    }

    private static Dictionary<string, object> SearchBody(RunContext ctx, Objective o, string query)
    {
        var body = new Dictionary<string, object>
        {
            ["query"] = query,
            ["type"] = "auto",
            ["numResults"] = ctx.Settings.ApproachB.NumResults,
            ["userLocation"] = o.Market,
            // The looser window for every objective: a tender published earlier can still be open, and verification judges it.
            ["startPublishedDate"] = ctx.Queries.SignalsSince + "T00:00:00.000Z",
            ["contents"] = new
            {
                text = new { maxCharacters = ctx.Settings.ApproachB.TextMaxCharacters },
                highlights = new { query = o.Text, maxCharacters = 600 },
            },
        };
        if (o.IsSocial) body["includeDomains"] = o.Platforms!;
        return body;
    }

    // ---------- C: Exa Agent ----------

    public static async Task RunC(RunContext ctx, IReadOnlyList<Objective> objectives, bool high, CancellationToken ct)
    {
        var c = ctx.Settings.ApproachC;
        var effort = high ? c.HighEffort : c.Effort;
        var approach = high ? "C-high" : "C";
        var chosen = high ? objectives.Where(o => c.HighEffortIds.Contains(o.Id)).ToList() : objectives.ToList();
        if (ctx.DryRun)
        {
            foreach (var o in chosen) DryRunWrite(ctx, approach, o.Id, AgentBody(ctx, o, effort));
            return;
        }

        using var exa = new ExaClient(ctx.Settings.ExaBaseUrl, ctx.Settings.ExaApiKey);
        await ForEach(ctx, approach, chosen, o => o.Id, async (o, token) =>
        {
            var clock = Stopwatch.StartNew();
            using var hold = ctx.Ledger.Reserve(Provider.Exa, Estimates.Agent(effort));
            var run = await Started(hold, () => exa.CreateAgentRun(AgentBody(ctx, o, effort), token), approach, "agent", o.Id, token);
            decimal? cost;
            try
            {
                var id = Str(run, "id");
                var deadline = DateTimeOffset.UtcNow.AddMinutes(c.TimeoutMinutes);
                while (Str(run, "status") is "queued" or "running")
                {
                    if (DateTimeOffset.UtcNow > deadline) break;
                    await Task.Delay(TimeSpan.FromSeconds(c.PollSeconds), token);
                    run = await exa.GetAgentRun(id, token);
                }

                cost = ExaClient.CostOf(run);
                hold.Commit(cost ?? Estimates.Agent(effort), approach, "agent", o.Id, estimated: cost is null, note: Str(run, "status"));
            }
            finally
            {
                // The run started, so it is paid for even when polling failed.
                hold.CommitEstimateIfOpen(approach, "agent", o.Id, "polling failed");
            }
            File.WriteAllText(ctx.Paths.Raw(ctx.RunName, approach, o.Id + ".json"), run.GetRawText());

            var status = Str(run, "status");
            var leads = run.TryGetProperty("output", out var output) && output.ValueKind == JsonValueKind.Object
                && output.TryGetProperty("structured", out var structured) && structured.ValueKind == JsonValueKind.Object
                ? LeadsOf(structured)
                : [];
            foreach (var lead in leads) JsonLines.Append(ctx.Paths.Candidates(ctx.RunName, approach), ToCandidate(approach, o.Id, lead));
            return new LogEntry
            {
                Approach = approach, Step = "agent", ObjectiveId = o.Id, Ok = status == "completed", Ms = clock.ElapsedMilliseconds,
                Usd = cost ?? Estimates.Agent(effort), Results = leads.Count,
                Error = status == "completed" ? null : $"status {status}: {(run.TryGetProperty("error", out var e) ? e.GetRawText() : "")}",
            };
        }, ct);
    }

    private static object AgentBody(RunContext ctx, Objective o, string effort) => new
    {
        query = Prompts.AgentQuery(o, ctx.Queries, ctx.Profile),
        systemPrompt = Prompts.SearchSystem(ctx.Profile),
        effort,
        outputSchema = Prompts.LeadListSchema(),
        metadata = new Dictionary<string, string> { ["pilot"] = "lead-search-stage-0", ["objective"] = o.Id },
    };

    // ---------- D: Exa Websets ----------

    public static async Task RunD(RunContext ctx, IReadOnlyList<WebsetSpec> websets, int? count, CancellationToken ct)
    {
        var d = ctx.Settings.ApproachD;
        var size = count ?? d.Count;
        if (ctx.DryRun)
        {
            foreach (var w in websets) DryRunWrite(ctx, "D", w.Id, WebsetBody(ctx, w, size));
            return;
        }

        using var exa = new ExaClient(ctx.Settings.ExaBaseUrl, ctx.Settings.ExaApiKey);
        await ForEach(ctx, "D", websets, w => w.Id, async (w, token) =>
        {
            var clock = Stopwatch.StartNew();
            using var hold = ctx.Ledger.Reserve(Provider.Exa, Estimates.Webset * size / 25m + 0.50m);
            var webset = await Started(hold, () => exa.CreateWebset(WebsetBody(ctx, w, size), token), "D", "webset", w.Id, token);
            var id = Str(webset, "id");
            decimal? cost;
            try
            {
                var deadline = DateTimeOffset.UtcNow.AddMinutes(d.TimeoutMinutes);
                while (!Finished(webset) && DateTimeOffset.UtcNow < deadline)
                {
                    await Task.Delay(TimeSpan.FromSeconds(d.PollSeconds), token);
                    webset = await exa.GetWebset(id, token);
                }

                if (!Finished(webset))
                {
                    // Left running, a Webset keeps searching and billing: stop it, then read what it reached.
                    await exa.CancelWebset(id, token);
                    webset = await exa.GetWebset(id, token);
                }

                // Exa reports cost per search, once it has finished, and only to pay-as-you-go teams.
                var costs = webset.TryGetProperty("searches", out var searches)
                    ? searches.EnumerateArray().Select(ExaClient.CostOf).ToList()
                    : [];
                cost = costs.Count > 0 && costs.All(x => x is not null) ? costs.Sum(x => x!.Value) : null;
                hold.Commit(cost ?? Estimates.Webset * size / 25m, "D", "webset", w.Id, estimated: cost is null, note: Str(webset, "status"));
            }
            finally
            {
                // The Webset started, so it is paid for even when polling or cancelling failed.
                hold.CommitEstimateIfOpen("D", "webset", w.Id, $"polling failed; check Webset {id} is not still running");
            }

            var items = new List<JsonElement>();
            string? cursor = null;
            do
            {
                var page = await exa.ListWebsetItems(id, cursor, token);
                items.AddRange(page.GetProperty("data").EnumerateArray().Select(x => x.Clone()));
                cursor = page.TryGetProperty("hasMore", out var more) && more.GetBoolean() ? Str(page, "nextCursor") : null;
            }
            while (!string.IsNullOrEmpty(cursor));

            File.WriteAllText(ctx.Paths.Raw(ctx.RunName, "D", w.Id + ".json"),
                JsonSerializer.Serialize(new { webset, items }, Json.Indented));
            foreach (var item in items) JsonLines.Append(ctx.Paths.Candidates(ctx.RunName, "D"), WebsetCandidate(w.Id, item));
            return new LogEntry
            {
                Approach = "D", Step = "webset", ObjectiveId = w.Id, Ok = Finished(webset), Ms = clock.ElapsedMilliseconds,
                Usd = cost ?? Estimates.Webset * size / 25m, Results = items.Count,
                Error = Finished(webset) ? null : $"not finished after {d.TimeoutMinutes} minutes",
            };
        }, ct);
    }

    private static bool Finished(JsonElement webset) =>
        Str(webset, "status") == "idle"
        && webset.TryGetProperty("searches", out var searches)
        && searches.EnumerateArray().All(s => Str(s, "status") is "completed" or "canceled");

    private static object WebsetBody(RunContext ctx, WebsetSpec w, int count) => new
    {
        title = $"Lead Search pilot {w.Id}",
        externalId = $"lsp-{ctx.RunName}-{w.Id}-{DateTime.UtcNow:yyyyMMddHHmm}",
        search = new
        {
            query = w.Query,
            count,
            entity = new { type = "company" },
            criteria = w.Criteria.Select(c => new { description = c }).ToList(),
        },
        metadata = new Dictionary<string, string> { ["pilot"] = "lead-search-stage-0" },
    };

    private static Candidate WebsetCandidate(string websetId, JsonElement item)
    {
        var properties = item.GetProperty("properties");
        var company = properties.TryGetProperty("company", out var c) && c.ValueKind == JsonValueKind.Object ? c : default;
        var evaluations = item.TryGetProperty("evaluations", out var e) && e.ValueKind == JsonValueKind.Array
            ? string.Join("; ", e.EnumerateArray().Select(x => $"{Str(x, "criterion")}: {Str(x, "satisfied")}"))
            : "";
        return new Candidate
        {
            Approach = "D",
            ObjectiveId = websetId,
            Url = Str(properties, "url"),
            Title = company.ValueKind == JsonValueKind.Object ? Str(company, "name") : "",
            Snippet = Cut(Str(properties, "description"), 1200),
            Claim = Cut(evaluations, 600),
            Organisation = company.ValueKind == JsonValueKind.Object ? Str(company, "name") : null,
            Country = company.ValueKind == JsonValueKind.Object ? Str(company, "location") : null,
        };
    }

    // ---------- shared ----------

    /// <summary>
    /// Sends a create call once. When it gets no answer (a timeout or a dropped connection, not a refusal), the run may
    /// have started on Exa's side, so its estimate is recorded before the error goes on.
    /// </summary>
    private static async Task<JsonElement> Started(
        CostLedger.Hold hold, Func<Task<JsonElement>> create, string approach, string step, string objectiveId, CancellationToken ct)
    {
        try
        {
            return await create();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            hold.CommitEstimateIfOpen(approach, step, objectiveId, "create got no answer; it may have started");
            throw;
        }
    }

    public static List<JsonElement> LeadsOf(JsonElement recorded) =>
        recorded.TryGetProperty("leads", out var leads) && leads.ValueKind == JsonValueKind.Array
            ? leads.EnumerateArray().Select(l => l.Clone()).ToList()
            : [];

    private static Candidate ToCandidate(string approach, string objectiveId, JsonElement lead) => new()
    {
        Approach = approach,
        ObjectiveId = objectiveId,
        Url = Str(lead, "source_url"),
        Title = Str(lead, "organisation"),
        Snippet = Str(lead, "evidence_quote"),
        Claim = Cut($"{Str(lead, "description")} (stage: {Str(lead, "stage")}, intent: {Str(lead, "intent")}, deadline: {Str(lead, "deadline")}, service: {Str(lead, "service")})", 800),
        ProviderDate = Str(lead, "published_date") is { Length: > 0 } d ? d : null,
        Organisation = Str(lead, "organisation"),
        Country = Str(lead, "country"),
    };

    public static string Str(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    public static string Cut(string text, int max) => text.Length <= max ? text : text[..max] + "…";

    private static void DryRunWrite(RunContext ctx, string approach, string id, object request)
    {
        var dir = Path.Combine(ctx.Paths.Run("dry-run"), approach);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, id + ".json"), JsonSerializer.Serialize(request, Json.Indented));
    }

    /// <summary>
    /// Runs the work for each item, a few at a time. Items this run already finished are skipped, so a stopped run
    /// can be resumed. A cap stops everything at once; too many failures pause the approach.
    /// </summary>
    private static async Task ForEach<T>(
        RunContext ctx, string approach, IEnumerable<T> items, Func<T, string> idOf,
        Func<T, CancellationToken, Task<LogEntry>> work, CancellationToken ct)
    {
        var done = JsonLines.Read<LogEntry>(ctx.Paths.Log(ctx.RunName))
            .Where(l => l.Ok && l.Approach == approach)
            .Select(l => l.ObjectiveId)
            .ToHashSet();
        var todo = items.Where(i => !done.Contains(idOf(i))).ToList();
        if (done.Count > 0) Console.WriteLine($"{approach}: {done.Count} already done in this run, {todo.Count} to go.");

        var guard = new FailureGuard(ctx.Settings.Caps);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        string? stopReason = null;
        try
        {
            await Parallel.ForEachAsync(todo, new ParallelOptions { MaxDegreeOfParallelism = ctx.Settings.Parallelism, CancellationToken = stop.Token },
                async (item, token) =>
                {
                    LogEntry entry;
                    try
                    {
                        entry = await work(item, token);
                    }
                    catch (CapReachedException e)
                    {
                        stopReason = e.Message;
                        await stop.CancelAsync();
                        return;
                    }
                    catch (OperationCanceledException) when (stop.IsCancellationRequested)
                    {
                        return;
                    }
                    catch (Exception e)
                    {
                        entry = new LogEntry { Approach = approach, ObjectiveId = idOf(item), Ok = false, Error = Cut(e.Message, 400) };
                    }

                    JsonLines.Append(ctx.Paths.Log(ctx.RunName), entry);
                    guard.Record(entry.Ok);
                    Console.WriteLine($"{approach} {entry.ObjectiveId}: {(entry.Ok ? "ok" : "FAILED")} · {entry.Results} results · ${entry.Usd:0.000} · {entry.Ms / 1000.0:0}s"
                        + (entry.Error is null ? "" : $" · {entry.Error}"));
                    if (guard.Tripped)
                    {
                        stopReason = $"paused: {guard.Describe()}";
                        await stop.CancelAsync();
                    }
                });
        }
        catch (OperationCanceledException) when (stopReason is not null)
        {
        }

        if (stopReason is not null) Console.WriteLine($"{approach} stopped. {stopReason}");
        Console.WriteLine($"Spent so far: Anthropic ${ctx.Ledger.Spent(Provider.Anthropic):0.00}, Exa ${ctx.Ledger.Spent(Provider.Exa):0.00}, total ${ctx.Ledger.TotalSpent:0.00}.");
    }
}
