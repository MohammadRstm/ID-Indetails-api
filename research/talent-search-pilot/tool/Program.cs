using TalentSearchPilot;

// The Talent Search Stage 0 pilot. `search`, `check` and `read-cvs` spend money unless given --dry-run; every other
// command is free. See README.md.

var paths = Paths.Find();
var settings = Settings.Load(paths.Root);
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
    Console.Error.WriteLine($"Stopped at the spending cap: {e.Message}");
    return 2;
}
catch (Exception e) when (e is InvalidOperationException or ArgumentException)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}

async Task<int> Run(string command)
{
    switch (command)
    {
        case "status":
            Status();
            return 0;

        case "check-key":
        {
            var problems = Cvs.CheckKey(paths, Json.Read<ArchetypeFile>(paths.Archetypes));
            foreach (var p in problems) Console.WriteLine(p);
            Console.WriteLine(problems.Count == 0 ? "The answer key matches every CV." : $"{problems.Count} problems in the answer key.");
            return problems.Count == 0 ? 0 : 1;
        }

        case "render-cvs":
            await Cvs.Render(paths, settings, cancel.Token);
            return 0;

        case "search":
        {
            var ctx = Context();
            var objectives = Objective.All(ctx.Archetypes);
            var ids = options.List("ids");
            if (ids.Count > 0)
            {
                var unknown = ids.Except(objectives.Select(o => o.Id)).ToList();
                if (unknown.Count > 0) throw new ArgumentException($"Unknown objective: {string.Join(", ", unknown)}.");
                objectives = objectives.Where(o => ids.Contains(o.Id)).ToList();
            }

            await Search.Run(ctx, objectives, cancel.Token);
            return 0;
        }

        case "check":
            await Checks.Run(Context(), options.Int("per-objective"), cancel.Token);
            return 0;

        case "read-cvs":
            await Cvs.Read(Context(), options.Value("model"), cancel.Token);
            return 0;

        case "review-sheet":
            Review.Sheet(Context());
            return 0;

        case "metrics":
            Review.Metrics(Context());
            return 0;

        case "purge":
        {
            var run = paths.Run(options.Value("run") ?? throw new ArgumentException("Say which run to delete: purge --run NAME."));
            if (Directory.Exists(run)) Directory.Delete(run, recursive: true);
            Console.WriteLine($"Deleted {run}. The ledger (runs/ledger.csv) is kept so the cap still holds.");
            return 0;
        }

        default:
            Console.WriteLine("""
                talent-search-pilot <command> [options]

                  status                      Key set or not, files, objectives, spend. Free.
                  check-key                   Check the CV answer key against the CVs' text. Free.
                  render-cvs                  Render the invented CVs to PDF (one to a picture) with the local browser. Free.
                  search [--ids A,B]          Approach A: Claude web search and fetch for each objective. Paid.
                  check [--per-objective N]   Check found candidates on their own pages; quotes verified by code. Paid.
                  read-cvs [--model M]        Read every invented CV with each model in Models:Read, no tools. Paid.
                  review-sheet                Write runs/<run>/review.csv for the blind review. Free.
                  metrics                     Write results/metrics.md (aggregate numbers only). Free.
                  purge --run NAME            Delete a run's raw data and personal details after the report. Free.

                  --run NAME                  Which run (default round1).
                  --dry-run                   For search, check and read-cvs: write the requests to runs/dry-run/, send nothing.
                """);
            return command == "help" ? 0 : 1;
    }
}

RunContext Context() => new()
{
    Paths = paths,
    Settings = settings,
    Archetypes = Json.Read<ArchetypeFile>(paths.Archetypes),
    Ledger = new CostLedger(options.Has("dry-run") ? null : paths.Ledger, settings.Caps.TotalUsd),
    RunName = options.Value("run") ?? "round1",
    DryRun = options.Has("dry-run"),
};

void Status()
{
    var ledger = new CostLedger(paths.Ledger, settings.Caps.TotalUsd);
    var archetypes = Json.Read<ArchetypeFile>(paths.Archetypes);
    Console.WriteLine($"Pilot root:    {paths.Root}");
    Console.WriteLine($"Anthropic key: {(string.IsNullOrWhiteSpace(settings.AnthropicApiKey) ? "NOT SET" : "set")}");
    Console.WriteLine($"Browser:       {(File.Exists(settings.BrowserPath) ? "found" : "NOT FOUND at " + settings.BrowserPath)}");
    Console.WriteLine($"Objectives:    {string.Join(", ", Objective.All(archetypes).Select(o => o.Id))}");
    Console.WriteLine($"Test CVs:      {(File.Exists(paths.CvAnswers) ? Cvs.Answers(paths).Cvs.Count + " in the answer key" : "answer key missing")}");
    Console.WriteLine($"Spent:         ${ledger.Spent:0.00} of ${ledger.Cap}");
    Console.WriteLine($"Models:        search {settings.Models.Search}, check {settings.Models.Verify}, CVs {string.Join(" and ", settings.Models.Read)}");
}

/// <summary>Command-line options: --name value, --name a,b, or a bare --flag.</summary>
internal sealed class Options
{
    private readonly Dictionary<string, string?> _values = new();

    public static Options Parse(IEnumerable<string> args)
    {
        var options = new Options();
        string? pending = null;
        foreach (var arg in args)
        {
            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                if (pending is not null) options._values[pending] = null;
                pending = arg[2..];
            }
            else if (pending is not null)
            {
                options._values[pending] = arg;
                pending = null;
            }
            else
            {
                throw new ArgumentException($"Unexpected argument: {arg}");
            }
        }

        if (pending is not null) options._values[pending] = null;
        return options;
    }

    public bool Has(string name) => _values.ContainsKey(name);

    public string? Value(string name) => _values.GetValueOrDefault(name);

    public int? Int(string name) => Value(name) is { } v ? int.Parse(v, System.Globalization.CultureInfo.InvariantCulture) : null;

    public List<string> List(string name) =>
        Value(name)?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList() ?? [];
}
