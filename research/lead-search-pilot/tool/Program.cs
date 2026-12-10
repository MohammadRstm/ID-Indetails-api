using System.Text.Json;
using System.Text.Json.Nodes;
using LeadSearchPilot;

// The Lead Search Stage 0 pilot. Every command but `run`, `prepare`, `triage` and `verify` is free, and those four
// are free too with --dry-run. See README.md.

var paths = PilotPaths.Find();
var settings = PilotSettings.Load(paths.Root);
var options = Options.Parse(args.Skip(1));
using var cancel = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancel.Cancel();
};

try
{
    return await Run(args.FirstOrDefault() ?? "help");
}
catch (CapReachedException e)
{
    Console.Error.WriteLine($"Stopped at a spending cap: {e.Message}");
    return 2;
}
catch (Exception e) when (e is InvalidOperationException or ArgumentException or ExaException)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}

async Task<int> Run(string command)
{
    switch (command)
    {
        case "profile":
        {
            var profile = await ProfileBuilder.Build(paths, settings, cancel.Token);
            File.WriteAllText(paths.Profile, JsonSerializer.Serialize(profile, Json.Indented) + "\n");
            Console.WriteLine($"Wrote data/profile.json ({profile.Source}).");
            return 0;
        }

        case "prepare":
            await Checks.Prepare(Context(), cancel.Token);
            return 0;

        case "run":
            return await RunApproaches(Context());

        case "triage":
            await Checks.Triage(Context(), cancel.Token);
            return 0;

        case "verify":
            await Checks.Verify(Context(), options.Int("per-approach"), cancel.Token);
            return 0;

        case "match":
            Review.Match(Context());
            return 0;

        case "review-sheet":
            Review.Sheet(Context());
            return 0;

        case "metrics":
            Metrics.Write(Context());
            return 0;

        case "status":
            Status();
            return 0;

        default:
            Console.WriteLine("""
                lead-search-pilot <command> [options]

                  profile                    Write data/profile.json (assumptions, plus the public website when its address is set). Free.
                  prepare [--dry-run]        Write approach B's rewrites into data/queries.json (Haiku 5.5, about $0.15).
                  run --approach A,B,C,C-high,D|all [--ids AR-01,FR-03] [--websets WS-1] [--count N] [--run NAME] [--dry-run]
                                             Run the objectives (all, or the chosen IDs) through the approaches.
                                             --dry-run writes every request to runs/dry-run/ and prints the estimate; it sends nothing.
                  triage [--run NAME] [--dry-run]                  Merge duplicates, then Haiku 5.5's first read.
                  verify [--run NAME] [--per-approach N] [--dry-run] Check sampled leads on their own pages (Opus 5.5).
                  match [--run NAME]         The local client check (data/clients.local.csv). Free.
                  review-sheet [--run NAME]  Write results/review.csv for your blind review. Free.
                  metrics [--run NAME]       Write results/metrics.md and results/labels.csv from the labels. Free.
                  status                     Spend against the caps, and whether the two keys are set.

                The run name defaults to "phase1".
                """);
            return command == "help" ? 0 : 1;
    }
}

RunContext Context()
{
    var dryRun = options.Flag("dry-run");
    return new RunContext
    {
        Paths = paths,
        Settings = settings,
        Queries = QueryFile.Load(paths.Queries),
        Profile = LoadProfile(),
        // A dry run records nothing, so it never touches the real ledger.
        Ledger = new CostLedger(dryRun ? null : paths.Ledger, settings.Caps),
        RunName = options.Value("run") ?? "phase1",
        DryRun = dryRun,
    };
}

Profile LoadProfile()
{
    if (File.Exists(paths.Profile)) return Profile.Load(paths.Profile);
    var profile = Profile.Load(paths.ProfileAssumptions);
    profile.Source = "assumptions only: run `profile` to write data/profile.json";
    return profile;
}

async Task<int> RunApproaches(RunContext ctx)
{
    var chosen = options.List("approach") ?? throw new ArgumentException("Say which approaches: --approach A,B,C,C-high,D or all.");
    var approaches = chosen.Contains("all") ? Review.ApproachOrder : Review.ApproachOrder.Where(chosen.Contains).ToArray();
    if (chosen.Except(Review.ApproachOrder).FirstOrDefault(a => a != "all") is { } unknown) throw new ArgumentException($"Unknown approach {unknown}.");

    var objectives = Pick(ctx.Queries.Objectives, o => o.Id, options.List("ids"));
    var websets = Pick(ctx.Queries.Websets, w => w.Id, options.List("websets"));
    var count = options.Int("count");

    Console.WriteLine($"Profile: {ctx.Profile.Source}.");
    Console.WriteLine($"Run \"{ctx.RunName}\": {objectives.Count} objectives, {websets.Count} Websets.");
    PrintEstimate(ctx, approaches, objectives, websets, count);
    if (!ctx.DryRun) SaveRunSettings(ctx, approaches, objectives, websets, count);

    foreach (var a in approaches)
    {
        if (cancel.IsCancellationRequested) break;
        switch (a)
        {
            case "A": await Approaches.RunA(ctx, objectives, cancel.Token); break;
            case "B": await Approaches.RunB(ctx, objectives, cancel.Token); break;
            case "C": await Approaches.RunC(ctx, objectives, high: false, cancel.Token); break;
            case "C-high": await Approaches.RunC(ctx, objectives, high: true, cancel.Token); break;
            case "D": await Approaches.RunD(ctx, websets, count, cancel.Token); break;
        }
    }

    if (ctx.DryRun)
    {
        Console.WriteLine($"Dry run: the requests are in {Path.GetRelativePath(paths.Root, ctx.Paths.Run("dry-run"))}. Nothing was sent.");
    }
    else
    {
        Console.WriteLine($"Spent so far: Anthropic ${ctx.Ledger.Spent(Provider.Anthropic):0.00}, Exa ${ctx.Ledger.Spent(Provider.Exa):0.00}, total ${ctx.Ledger.TotalSpent:0.00} of ${settings.Caps.TotalUsd}.");
    }

    return 0;
}

static List<T> Pick<T>(List<T> all, Func<T, string> idOf, List<string>? ids)
{
    if (ids is null) return all;
    var unknown = ids.Except(all.Select(idOf)).ToList();
    if (unknown.Count > 0) throw new ArgumentException($"Unknown IDs: {string.Join(", ", unknown)}.");
    return all.Where(x => ids.Contains(idOf(x))).ToList();
}

void PrintEstimate(RunContext ctx, string[] approaches, List<Objective> objectives, List<WebsetSpec> websets, int? count)
{
    var c = settings.ApproachC;
    var size = count ?? settings.ApproachD.Count;
    var lines = new List<(string Item, decimal Usd)>();
    foreach (var a in approaches)
    {
        switch (a)
        {
            case "A":
                var forA = Approaches.ObjectivesForA(settings.ApproachA, objectives).Count;
                lines.Add(($"A: {forA} objectives × ${Estimates.ApproachAObjective}", forA * Estimates.ApproachAObjective));
                break;
            case "B":
                lines.Add(($"B: {objectives.Count * 2} searches × ${Estimates.ExaSearch}", objectives.Count * 2 * Estimates.ExaSearch));
                var missing = objectives.Count(o => string.IsNullOrWhiteSpace(o.Rewrite));
                if (missing > 0) lines.Add(($"B: {missing} rewrites still to write (`prepare`)", missing * Estimates.Rewrite));
                break;
            case "C": lines.Add(($"C: {objectives.Count} agent runs at {c.Effort} × ${Estimates.Agent(c.Effort)}", objectives.Count * Estimates.Agent(c.Effort))); break;
            case "C-high":
                var high = objectives.Count(o => c.HighEffortIds.Contains(o.Id));
                lines.Add(($"C-high: {high} agent runs at {c.HighEffort} × ${Estimates.Agent(c.HighEffort)}", high * Estimates.Agent(c.HighEffort)));
                break;
            case "D": lines.Add(($"D: {websets.Count} Websets of {size} × about ${Estimates.Webset * size / 25m:0.00}", websets.Count * Estimates.Webset * size / 25m)); break;
        }
    }

    Console.WriteLine("Estimate (list prices):");
    foreach (var (item, usd) in lines) Console.WriteLine($"  {item,-60} ${usd,6:0.00}");
    Console.WriteLine($"  {"Total for this command",-60} ${lines.Sum(l => l.Usd),6:0.00}");
    Console.WriteLine($"  Then triage (about ${Estimates.TriageBatch} per {settings.Triage.BatchSize} results) and verification (up to {settings.Verify.PerApproach} leads per approach × ${Estimates.Verification}).");
    Console.WriteLine($"  Already spent: ${ctx.Ledger.TotalSpent:0.00} of the ${settings.Caps.TotalUsd} cap (Anthropic ${ctx.Ledger.Spent(Provider.Anthropic):0.00} of ${settings.Caps.AnthropicUsd}, Exa ${ctx.Ledger.Spent(Provider.Exa):0.00} of ${settings.Caps.ExaUsd}).");
}

/// <summary>Each run keeps the settings it ran with beside its output, without the keys.</summary>
void SaveRunSettings(RunContext ctx, string[] approaches, List<Objective> objectives, List<WebsetSpec> websets, int? count)
{
    var copy = JsonSerializer.SerializeToNode(settings, Json.Options)!.AsObject();
    copy.Remove("anthropicApiKey");
    copy.Remove("exaApiKey");
    var record = new JsonObject
    {
        ["startedUtc"] = DateTimeOffset.UtcNow.ToString("O"),
        ["approaches"] = new JsonArray(approaches.Select(a => (JsonNode?)a).ToArray()),
        ["objectives"] = new JsonArray(objectives.Select(o => (JsonNode?)o.Id).ToArray()),
        ["websets"] = new JsonArray(websets.Select(w => (JsonNode?)w.Id).ToArray()),
        ["count"] = count,
        ["profileSource"] = ctx.Profile.Source,
        ["settings"] = copy,
    };
    Directory.CreateDirectory(ctx.Paths.Run(ctx.RunName));
    var path = Path.Combine(ctx.Paths.Run(ctx.RunName), $"settings-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json");
    File.WriteAllText(path, record.ToJsonString(Json.Indented) + "\n");
}

void Status()
{
    var ledger = new CostLedger(paths.Ledger, settings.Caps);
    Console.WriteLine($"Pilot folder: {paths.Root}");
    Console.WriteLine($"Pilot:AnthropicApiKey: {(string.IsNullOrWhiteSpace(settings.AnthropicApiKey) ? "missing" : "set")}");
    Console.WriteLine($"Pilot:ExaApiKey:       {(string.IsNullOrWhiteSpace(settings.ExaApiKey) ? "missing" : "set")}");
    Console.WriteLine($"Website address:       {(string.IsNullOrWhiteSpace(settings.WebsiteBaseUrl) ? "not set (the profile uses the assumptions only)" : "set")}");
    Console.WriteLine($"Client list:           {(File.Exists(paths.Clients) ? "present" : "missing (every lead stays \"not checked\")")}");
    Console.WriteLine($"Profile:               {(File.Exists(paths.Profile) ? Profile.Load(paths.Profile).Source : "not written yet")}");
    var queries = QueryFile.Load(paths.Queries);
    Console.WriteLine($"Objectives:            {queries.Objectives.Count} ({queries.Objectives.Count(o => !string.IsNullOrWhiteSpace(o.Rewrite))} with a rewrite), {queries.Websets.Count} Websets");
    Console.WriteLine($"Spent:                 Anthropic ${ledger.Spent(Provider.Anthropic):0.00} of ${settings.Caps.AnthropicUsd}, Exa ${ledger.Spent(Provider.Exa):0.00} of ${settings.Caps.ExaUsd}, total ${ledger.TotalSpent:0.00} of ${settings.Caps.TotalUsd}");
}

/// <summary>--name value, --name a,b,c and --flag.</summary>
internal sealed class Options(Dictionary<string, string?> values)
{
    public static Options Parse(IEnumerable<string> args)
    {
        var values = new Dictionary<string, string?>();
        var list = args.ToList();
        for (var i = 0; i < list.Count; i++)
        {
            if (!list[i].StartsWith("--", StringComparison.Ordinal)) throw new ArgumentException($"Unexpected argument {list[i]}.");
            var name = list[i][2..];
            var hasValue = i + 1 < list.Count && !list[i + 1].StartsWith("--", StringComparison.Ordinal);
            values[name] = hasValue ? list[++i] : null;
        }

        return new Options(values);
    }

    public bool Flag(string name) => values.ContainsKey(name);

    public string? Value(string name) => values.GetValueOrDefault(name);

    public int? Int(string name) => Value(name) is { } v ? int.Parse(v, System.Globalization.CultureInfo.InvariantCulture) : null;

    public List<string>? List(string name) =>
        Value(name)?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
}
