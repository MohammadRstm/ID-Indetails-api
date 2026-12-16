using System.Diagnostics;
using System.Text.Json;
using Anthropic.Models.Messages;

namespace TalentSearchPilot;

public sealed class RunContext
{
    public required Paths Paths { get; init; }
    public required Settings Settings { get; init; }
    public required ArchetypeFile Archetypes { get; init; }
    public required CostLedger Ledger { get; init; }
    public required string RunName { get; init; }
    public bool DryRun { get; init; }

    public DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    public Archetype ArchetypeOf(string objectiveId) =>
        Archetypes.Archetypes.First(a => objectiveId.StartsWith(a.Id + "-", StringComparison.Ordinal));

    public void WriteDryRun(string step, string item, object request)
    {
        Directory.CreateDirectory(Paths.DryRun);
        File.WriteAllText(Path.Combine(Paths.DryRun, $"{step}-{item}.json"), JsonSerializer.Serialize(request, Json.Indented));
    }
}

/// <summary>
/// Approach A: Claude searches the web and reads pages for one archetype in one language, and records everyone who
/// says on a page that they are open to work. Results go to runs/&lt;run&gt;/candidates.jsonl, merged by address.
/// </summary>
public static class Search
{
    public static async Task Run(RunContext ctx, IReadOnlyList<Objective> objectives, CancellationToken ct)
    {
        var s = ctx.Settings.Search;
        var done = JsonLines.Read<LogEntry>(ctx.Paths.Log(ctx.RunName)).Where(l => l.Step == "search" && l.Ok).Select(l => l.Item).ToHashSet();
        var todo = objectives.Where(o => !done.Contains(o.Id)).ToList();
        Console.WriteLine($"{objectives.Count} objectives; {todo.Count} to search (about ${todo.Count * Estimates.SearchObjective:0.00}, at most ${todo.Count * ctx.Settings.Caps.PerObjectiveUsd:0.00}).");

        if (ctx.DryRun)
        {
            foreach (var o in todo)
            {
                ctx.WriteDryRun("search", o.Id, new
                {
                    model = ctx.Settings.Models.Search,
                    effort = ctx.Settings.Models.Effort,
                    max_tokens = s.MaxTokens,
                    system = Prompts.SearchSystem(),
                    user = Prompts.SearchUser(o),
                    tools = new object[]
                    {
                        new { type = "web_search_20260318", max_uses = s.MaxSearches },
                        new { type = "web_fetch_20260318", max_uses = s.MaxFetches, max_content_tokens = s.MaxFetchTokens },
                        new { name = "record_candidates", strict = true, input_schema = Prompts.CandidateListSchema() },
                    },
                });
            }

            Console.WriteLine($"Wrote {todo.Count} requests to runs/dry-run/. Nothing was sent.");
            return;
        }

        var claude = new Claude(ctx.Settings, ctx.Ledger);
        var guard = new FailureGuard(ctx.Settings.Caps);
        await Parallel.ForEachAsync(todo, new ParallelOptions { MaxDegreeOfParallelism = ctx.Settings.Parallelism, CancellationToken = ct }, async (o, token) =>
        {
            if (guard.Tripped) return;
            var clock = Stopwatch.StartNew();
            try
            {
                var request = new MessageCreateParams
                {
                    Model = ctx.Settings.Models.Search,
                    MaxTokens = s.MaxTokens,
                    System = Prompts.SearchSystem(),
                    Messages = [new MessageParam { Role = Role.User, Content = Prompts.SearchUser(o) }],
                    Tools =
                    [
                        // No user_location: the search provider refuses LB, CG and GH (Lead Search measured it), so the
                        // prompt puts the place in the query words for every market alike.
                        new ToolUnion(new WebSearchTool20260318 { MaxUses = s.MaxSearches }),
                        new ToolUnion(new WebFetchTool20260318 { MaxUses = s.MaxFetches, MaxContentTokens = s.MaxFetchTokens }),
                        Claude.RecordingTool("record_candidates", "Record everyone found for this search, once, at the end.", Prompts.CandidateListSchema()),
                    ],
                    OutputConfig = new OutputConfig { Effort = Enum.Parse<Effort>(ctx.Settings.Models.Effort, ignoreCase: true) },
                };
                var result = await claude.RunUntilRecorded(request, "record_candidates", s.MaxRoundTrips, Estimates.SearchTrip,
                    ctx.Settings.Caps.PerObjectiveUsd, "search", o.Id, token);
                File.WriteAllText(ctx.Paths.Raw(ctx.RunName, "search", o.Id + ".json"), "[" + string.Join(",\n", result.Raw) + "]");

                var candidates = result.Recorded is { } recorded ? CandidatesOf(recorded, o.Id) : [];
                foreach (var c in candidates) JsonLines.Append(ctx.Paths.Candidates(ctx.RunName), c);
                if (result.Recorded is { } r && r.TryGetProperty("queries_used", out var queries))
                {
                    File.WriteAllText(ctx.Paths.Raw(ctx.RunName, "queries", o.Id + ".json"), queries.GetRawText());
                }

                var ok = result.Problem is null;
                guard.Record(ok);
                JsonLines.Append(ctx.Paths.Log(ctx.RunName), new LogEntry
                {
                    Step = "search", Item = o.Id, Ok = ok, Ms = clock.ElapsedMilliseconds, Usd = result.Usd,
                    Results = candidates.Count, Searches = result.Searches, Fetches = result.Fetches, Error = result.Problem,
                });
                Console.WriteLine($"{o.Id}: {candidates.Count} candidates, {result.Searches} searches, {result.Fetches} fetches, ${result.Usd:0.00}{(ok ? "" : " — " + result.Problem)}");
            }
            catch (CapReachedException)
            {
                throw;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                guard.Record(false);
                JsonLines.Append(ctx.Paths.Log(ctx.RunName), new LogEntry { Step = "search", Item = o.Id, Ok = false, Ms = clock.ElapsedMilliseconds, Error = Cut(e.Message, 400) });
                Console.WriteLine($"FAILED {o.Id}: {Cut(e.Message, 200)}");
            }
        });

        if (guard.Tripped) Console.WriteLine($"Search paused: {guard.Describe()}.");
        Console.WriteLine($"Spent so far: ${ctx.Ledger.Spent:0.00} of ${ctx.Ledger.Cap}.");
    }

    public static List<Candidate> CandidatesOf(JsonElement recorded, string objectiveId)
    {
        if (!recorded.TryGetProperty("candidates", out var list) || list.ValueKind != JsonValueKind.Array) return [];
        var found = new List<Candidate>();
        foreach (var e in list.EnumerateArray())
        {
            var profile = Str(e, "profile_url");
            var source = Str(e, "source_url");
            var url = profile.Length > 0 ? profile : source;
            if (url.Length == 0) continue;
            found.Add(new Candidate
            {
                Key = Urls.Canonical(url),
                ObjectiveId = objectiveId,
                ProfileUrl = url,
                SourceUrl = source,
                RoleOnPage = Str(e, "role_on_page"),
                PlaceOnPage = Str(e, "place_on_page"),
                AvailabilityQuote = Quotes.Short(Str(e, "availability_quote")),
                AvailabilityDate = Str(e, "availability_date"),
                Evidence = e.TryGetProperty("evidence", out var ev) && ev.ValueKind == JsonValueKind.Array
                    ? ev.EnumerateArray().Select(x => new ItemEvidence { RequirementId = Str(x, "requirement_id"), Quote = Quotes.Short(Str(x, "quote")), Status = "met" }).ToList()
                    : [],
            });
        }

        return found;
    }

    /// <summary>One row per person and objective: the same address found twice for one objective is kept once.</summary>
    public static List<Candidate> Merge(IEnumerable<Candidate> candidates) =>
        candidates.GroupBy(c => (c.ObjectiveId, c.Key)).Select(g => g.First()).ToList();

    public static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    public static string Cut(string text, int max) => text.Length <= max ? text : text[..max] + "…";
}
