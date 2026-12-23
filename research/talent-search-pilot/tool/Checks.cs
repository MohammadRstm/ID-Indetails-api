using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Anthropic.Models.Messages;

namespace TalentSearchPilot;

/// <summary>
/// Checks each found candidate on their own page: the model reads the page with web fetch and records what it shows,
/// then code keeps only quotes that are really on the fetched page and sets availability from the dates.
/// </summary>
public static class Checks
{
    /// <summary>Up to <paramref name="perObjective"/> candidates per objective, in a fixed order that doesn't favour any source.</summary>
    public static List<Candidate> Sample(IEnumerable<Candidate> candidates, int perObjective) =>
        Search.Merge(candidates)
            .GroupBy(c => c.ObjectiveId)
            .SelectMany(g => g.OrderBy(c => Rank(c.Key)).Take(perObjective))
            .ToList();

    private static string Rank(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("talent-pilot:" + key)));

    public static async Task Run(RunContext ctx, int? perObjective, CancellationToken ct)
    {
        var v = ctx.Settings.Verify;
        var sample = Sample(JsonLines.Read<Candidate>(ctx.Paths.Candidates(ctx.RunName)), perObjective ?? v.PerObjective);
        var done = JsonLines.Read<CandidateCheck>(ctx.Paths.Checks(ctx.RunName)).Select(c => (c.ObjectiveId, c.Key)).ToHashSet();
        var todo = sample.Where(c => !done.Contains((c.ObjectiveId, c.Key))).ToList();
        var linkedIn = todo.Count(c => Urls.IsLinkedIn(c.ProfileUrl));
        Console.WriteLine($"{sample.Count} candidates sampled; {todo.Count} to check (about ${todo.Count * Estimates.Check:0.00}). {linkedIn} are LinkedIn pages, which web fetch refuses: they will come back unverifiable.");

        if (ctx.DryRun)
        {
            foreach (var c in todo.Take(3))
            {
                ctx.WriteDryRun("check", c.ObjectiveId + "-" + Rank(c.Key)[..8], new
                {
                    model = ctx.Settings.Models.Verify,
                    system = Prompts.CheckSystem(),
                    user = Prompts.CheckUser(c, ctx.ArchetypeOf(c.ObjectiveId)),
                    tools = new object[]
                    {
                        new { type = "web_fetch_20260318", max_uses = 2, max_content_tokens = v.MaxFetchTokens },
                        new { name = "record_check", strict = true, input_schema = Prompts.CheckSchema() },
                    },
                });
            }

            Console.WriteLine("Wrote up to 3 sample requests to runs/dry-run/. Nothing was sent.");
            return;
        }

        var claude = new Claude(ctx.Settings, ctx.Ledger);
        var guard = new FailureGuard(ctx.Settings.Caps);
        await Parallel.ForEachAsync(todo, new ParallelOptions { MaxDegreeOfParallelism = ctx.Settings.Parallelism, CancellationToken = ct }, async (c, token) =>
        {
            if (guard.Tripped) return;
            var clock = Stopwatch.StartNew();
            var archetype = ctx.ArchetypeOf(c.ObjectiveId);
            try
            {
                var request = new MessageCreateParams
                {
                    Model = ctx.Settings.Models.Verify,
                    MaxTokens = v.MaxTokens,
                    System = Prompts.CheckSystem(),
                    Messages = [new MessageParam { Role = Role.User, Content = Prompts.CheckUser(c, archetype) }],
                    Tools =
                    [
                        new ToolUnion(new WebFetchTool20260318 { MaxUses = 2, MaxContentTokens = v.MaxFetchTokens }),
                        Claude.RecordingTool("record_check", "Record the check of this candidate, once, at the end.", Prompts.CheckSchema()),
                    ],
                    OutputConfig = new OutputConfig { Effort = Enum.Parse<Effort>(ctx.Settings.Models.Effort, ignoreCase: true) },
                };
                var result = await claude.RunUntilRecorded(request, "record_check", v.MaxRoundTrips, Estimates.CheckTrip,
                    ctx.Settings.Caps.PerCheckUsd, "check", c.Key, token);
                File.WriteAllText(ctx.Paths.Raw(ctx.RunName, "check", Rank(c.Key)[..16] + ".json"), "[" + string.Join(",\n", result.Raw) + "]");
                if (result.Recorded is not { } recorded)
                {
                    throw new InvalidOperationException(result.Problem ?? "no check recorded");
                }

                var check = CheckRules.Apply(FromRecord(c, recorded, result.Pages), archetype, result.Pages, ctx.Today, ctx.Settings.AvailabilityWindowDays);
                check.Usd = result.Usd;
                JsonLines.Append(ctx.Paths.Checks(ctx.RunName), check);
                JsonLines.Append(ctx.Paths.Log(ctx.RunName), new LogEntry { Step = "check", Item = c.Key, Ok = true, Ms = clock.ElapsedMilliseconds, Usd = result.Usd, Results = 1, Fetches = result.Fetches });
                guard.Record(true);
                Console.WriteLine($"{c.ObjectiveId}: {check.SuggestedLabel}, availability {check.AvailabilityState} (${result.Usd:0.000})");
            }
            catch (CapReachedException)
            {
                throw;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                guard.Record(false);
                JsonLines.Append(ctx.Paths.Log(ctx.RunName), new LogEntry { Step = "check", Item = c.Key, Ok = false, Ms = clock.ElapsedMilliseconds, Error = Search.Cut(e.Message, 400) });
                Console.WriteLine($"FAILED check for {c.ObjectiveId}: {Search.Cut(e.Message, 200)}");
            }
        });

        if (guard.Tripped) Console.WriteLine($"Checks paused: {guard.Describe()}.");
        Console.WriteLine($"Spent so far: ${ctx.Ledger.Spent:0.00} of ${ctx.Ledger.Cap}.");
    }

    public static CandidateCheck FromRecord(Candidate c, JsonElement r, IReadOnlyList<FetchedPage> pages) => new()
    {
        Key = c.Key,
        ObjectiveId = c.ObjectiveId,
        Url = c.ProfileUrl,
        Fetched = pages.Any(p => p.Text.Length > 0),
        FetchError = pages.FirstOrDefault(p => p.Error is not null)?.Error ?? (pages.Count == 0 ? "nothing fetched" : ""),
        RetrievedAt = pages.FirstOrDefault(p => p.Text.Length > 0)?.RetrievedAt ?? "",
        IndividualPerson = Bool(r, "individual_person"),
        OwnPage = Bool(r, "own_page"),
        RoleMatches = Bool(r, "role_matches"),
        AvailabilityQuote = Search.Str(r, "availability_quote"),
        AvailabilityDate = Search.Str(r, "availability_date"),
        Items = r.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array
            ? items.EnumerateArray().Select(i => new ItemEvidence
            {
                RequirementId = Search.Str(i, "requirement_id"),
                Status = Search.Str(i, "status"),
                Quote = Search.Str(i, "quote"),
            }).ToList()
            : [],
    };

    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
}
