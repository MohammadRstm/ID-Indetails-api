using System.Globalization;

namespace TalentSearchPilot;

/// <summary>List prices used to cost each Anthropic call from its usage.</summary>
public static class Pricing
{
    // USD per million tokens, input and output, at list price (December 2026).
    private static readonly Dictionary<string, (decimal Input, decimal Output)> Models = new()
    {
        ["claude-opus-5-5"] = (4m, 20m),
        ["claude-sonnet-5-5"] = (2m, 10m),
        ["claude-haiku-5-5"] = (0.10m, 0.50m),
    };

    public const decimal WebSearchUsd = 0.01m;

    public static bool Knows(string model) => Models.ContainsKey(model);

    /// <summary>
    /// One Messages call: input at the model's price, cache reads at a tenth of it, cache writes at 1.25 times, output
    /// at the output price, and $10 per 1,000 web searches. Web fetch costs only its tokens.
    /// </summary>
    public static decimal Claude(string model, long input, long output, long cacheRead = 0, long cacheWrite = 0, long searches = 0)
    {
        if (!Models.TryGetValue(model, out var price))
        {
            throw new InvalidOperationException($"No price for {model}: add it to Pricing before running.");
        }

        var tokens = input * price.Input + cacheRead * price.Input * 0.1m + cacheWrite * price.Input * 1.25m + output * price.Output;
        return tokens / 1_000_000m + searches * WebSearchUsd;
    }
}

/// <summary>What calls are expected to cost: shown by dry runs, and held against the cap before each call.</summary>
public static class Estimates
{
    /// <summary>
    /// One search objective on Opus with 4 searches and 3 fetches of 8,000 tokens. Lead Search measured $0.30 to $0.95
    /// (average $0.52) with 3 searches and 2 fetches; one more of each adds roughly a third.
    /// </summary>
    public const decimal SearchObjective = 0.70m;

    /// <summary>Room held for one round trip of a search: its worst case (180,000 tokens in, 16,000 out), not its average.</summary>
    public const decimal SearchTrip = 1.10m;

    /// <summary>Checking one candidate on their own page: Lead Search measured $0.07 to $0.43, $0.14 on average.</summary>
    public const decimal Check = 0.14m;

    public const decimal CheckTrip = 0.20m;

    /// <summary>Reading one CV of one or two pages, by model, with room to spare.</summary>
    public static decimal CvRead(string model) => model.Contains("haiku") ? 0.01m : model.Contains("opus") ? 0.12m : 0.06m;
}

public sealed class CapReachedException(string message) : Exception(message);

/// <summary>
/// Every paid call goes through here. Before the call, room for its estimate is held against the cap; after it, the
/// actual cost is written to runs/ledger.csv. The ledger is read back at start, so the cap holds across every command.
/// </summary>
public sealed class CostLedger
{
    private const string Header = "utc,step,item,usd,note";
    private readonly object _gate = new();
    private readonly string? _path;
    private readonly decimal _cap;
    private decimal _spent;
    private decimal _held;

    public CostLedger(string? path, decimal cap)
    {
        _path = path;
        _cap = cap;
        if (path is null || !File.Exists(path)) return;
        foreach (var line in File.ReadLines(path).Skip(1))
        {
            var cells = Csv.Split(line);
            if (cells.Count >= 4) _spent += decimal.Parse(cells[3], CultureInfo.InvariantCulture);
        }
    }

    public decimal Spent
    {
        get { lock (_gate) return _spent; }
    }

    public decimal Cap => _cap;

    /// <summary>Holds room for a call; throws <see cref="CapReachedException"/> if the call could pass the cap.</summary>
    public Hold Reserve(decimal estimate)
    {
        lock (_gate)
        {
            if (_spent + _held + estimate > _cap)
            {
                throw new CapReachedException($"The pilot would pass its ${_cap} cap (spent ${_spent:0.00}, held ${_held:0.00}).");
            }

            _held += estimate;
            return new Hold(this, estimate);
        }
    }

    private void Settle(decimal held, decimal? actual, string step, string item, string note)
    {
        lock (_gate)
        {
            _held -= held;
            if (actual is not { } usd) return;
            _spent += usd;
            if (_path is null) return;
            if (!File.Exists(_path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                File.WriteAllText(_path, Header + "\n");
            }

            File.AppendAllText(_path, Csv.Line(
                DateTimeOffset.UtcNow.ToString("O"), step, item, usd.ToString("0.000000", CultureInfo.InvariantCulture), note) + "\n");
        }
    }

    /// <summary>Room held for one call. Commit records what it cost; disposing without a commit releases the room.</summary>
    public sealed class Hold(CostLedger ledger, decimal estimate) : IDisposable
    {
        private bool _settled;

        public void Commit(decimal actual, string step, string item, string note = "")
        {
            if (_settled) return;
            _settled = true;
            ledger.Settle(estimate, actual, step, item, note);
        }

        public void Dispose()
        {
            if (_settled) return;
            _settled = true;
            ledger.Settle(estimate, null, "", "", "");
        }
    }
}

/// <summary>Pauses a step when too many of its calls fail: more than the set rate after the set number of calls.</summary>
public sealed class FailureGuard(CapSettings caps)
{
    private int _calls;
    private int _failures;

    public void Record(bool ok)
    {
        Interlocked.Increment(ref _calls);
        if (!ok) Interlocked.Increment(ref _failures);
    }

    public bool Tripped =>
        _calls >= caps.MinCallsBeforeFailureCheck && (double)_failures / _calls > caps.MaxFailureRate;

    public string Describe() => $"{_failures} of {_calls} calls failed";
}

public static class Csv
{
    public static string Line(params string[] cells) => string.Join(",", cells.Select(Escape));

    private static string Escape(string cell) =>
        cell.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + cell.Replace("\"", "\"\"") + "\"" : cell;

    /// <summary>Splits one CSV line written by <see cref="Line"/>.</summary>
    public static List<string> Split(string line)
    {
        var cells = new List<string>();
        var current = new System.Text.StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { current.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else current.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { cells.Add(current.ToString()); current.Clear(); }
            else current.Append(c);
        }

        cells.Add(current.ToString());
        return cells;
    }
}
