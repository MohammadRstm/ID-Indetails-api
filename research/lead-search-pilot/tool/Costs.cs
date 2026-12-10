using System.Globalization;

namespace LeadSearchPilot;

public enum Provider
{
    Anthropic,
    Exa,
}

/// <summary>List prices used to cost each Anthropic call from its usage. Exa reports its own cost on every response.</summary>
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
    /// The cost of one Messages call: input at the model's price, cache reads at a tenth of it, cache writes (5-minute)
    /// at 1.25 times, output at the output price, and $10 per 1,000 web searches. Web fetch costs only its tokens.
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

/// <summary>What each call is expected to cost, from the plan: used for dry runs and to hold room under the caps.</summary>
public static class Estimates
{
    /// <summary>
    /// A on the lean settings (3 searches, 2 fetches, 8,000-token pages), not yet measured. The smoke run's 5 searches and
    /// 4 fetches of 12,000 tokens cost $0.76 to $1.31 an objective: every search and page is read again at each step.
    /// </summary>
    public const decimal ApproachAObjective = 0.45m;

    /// <summary>
    /// Room held for one round trip of A: its worst case, not its average. The smoke run's dearest trip read 298,000
    /// tokens; on the lean settings allow 180,000 ($0.72) and the full MaxTokens out (16,000, $0.32).
    /// </summary>
    public const decimal ApproachATrip = 1.10m;
    public const decimal ExaSearch = 0.017m;
    public const decimal Rewrite = 0.002m;
    public const decimal AgentMedium = 0.10m;
    public const decimal AgentHigh = 0.50m;
    public const decimal Webset = 1.50m;
    public const decimal TriageBatch = 0.002m;
    /// <summary>Measured in the smoke run: $0.07 to $0.43 a lead, $0.14 on average (the plan said $0.06).</summary>
    public const decimal Verification = 0.14m;

    public static decimal Agent(string effort) => effort switch
    {
        "minimal" => 0.012m,
        "low" => 0.025m,
        "medium" => AgentMedium,
        "high" => AgentHigh,
        "xhigh" => 1.00m,
        _ => throw new InvalidOperationException($"Effort {effort} has no fixed price; the pilot uses fixed efforts only."),
    };
}

public sealed class CapReachedException(string message) : Exception(message);

/// <summary>
/// Every paid call goes through here. Before the call, room for its estimate is held against the overall cap and the
/// provider's cap; after it, the actual cost is written to runs/ledger.csv. The ledger is read back at start, so the
/// caps hold across every command and every run.
/// </summary>
public sealed class CostLedger
{
    private const string Header = "utc,provider,approach,step,objective,usd,estimated,note";
    private readonly object _gate = new();
    private readonly string? _path;
    private readonly CapSettings _caps;
    private readonly Dictionary<Provider, decimal> _spent = new() { [Provider.Anthropic] = 0m, [Provider.Exa] = 0m };
    private readonly Dictionary<Provider, decimal> _held = new() { [Provider.Anthropic] = 0m, [Provider.Exa] = 0m };

    public CostLedger(string? path, CapSettings caps)
    {
        _path = path;
        _caps = caps;
        if (path is null || !File.Exists(path)) return;
        foreach (var line in File.ReadLines(path).Skip(1))
        {
            var cells = Csv.Split(line);
            if (cells.Count < 6) continue;
            _spent[Enum.Parse<Provider>(cells[1])] += decimal.Parse(cells[5], CultureInfo.InvariantCulture);
        }
    }

    public decimal Spent(Provider provider)
    {
        lock (_gate) return _spent[provider];
    }

    public decimal TotalSpent
    {
        get { lock (_gate) return _spent.Values.Sum(); }
    }

    public decimal Cap(Provider provider) => provider == Provider.Anthropic ? _caps.AnthropicUsd : _caps.ExaUsd;

    /// <summary>Holds room for a call; throws <see cref="CapReachedException"/> if the call could pass a cap.</summary>
    public Hold Reserve(Provider provider, decimal estimate)
    {
        lock (_gate)
        {
            var providerTotal = _spent[provider] + _held[provider] + estimate;
            if (providerTotal > Cap(provider))
            {
                throw new CapReachedException($"{provider} would pass its ${Cap(provider)} cap (spent ${_spent[provider]:0.00}, held ${_held[provider]:0.00}).");
            }

            var total = _spent.Values.Sum() + _held.Values.Sum() + estimate;
            if (total > _caps.TotalUsd)
            {
                throw new CapReachedException($"The pilot would pass its ${_caps.TotalUsd} overall cap (spent ${_spent.Values.Sum():0.00}).");
            }

            _held[provider] += estimate;
            return new Hold(this, provider, estimate);
        }
    }

    private void Settle(Provider provider, decimal held, decimal? actual, string approach, string step, string objective, bool estimated, string note)
    {
        lock (_gate)
        {
            _held[provider] -= held;
            if (actual is not { } usd) return;
            _spent[provider] += usd;
            if (_path is null) return;
            if (!File.Exists(_path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                File.WriteAllText(_path, Header + "\n");
            }

            File.AppendAllText(_path, Csv.Line(
                DateTimeOffset.UtcNow.ToString("O"), provider.ToString(), approach, step, objective,
                usd.ToString("0.000000", CultureInfo.InvariantCulture), estimated ? "yes" : "no", note) + "\n");
        }
    }

    /// <summary>Room held for one call. Commit records what it cost; disposing without a commit releases the room.</summary>
    public sealed class Hold(CostLedger ledger, Provider provider, decimal estimate) : IDisposable
    {
        private bool _settled;

        public void Commit(decimal actual, string approach, string step, string objective, bool estimated = false, string note = "")
        {
            if (_settled) return;
            _settled = true;
            ledger.Settle(provider, estimate, actual, approach, step, objective, estimated, note);
        }

        /// <summary>
        /// For a call that may have been paid although no cost came back (a started run whose polling failed): records
        /// the estimate, marked as one, unless the hold was already settled.
        /// </summary>
        public void CommitEstimateIfOpen(string approach, string step, string objective, string note)
        {
            Commit(estimate, approach, step, objective, estimated: true, note);
        }

        public void Dispose()
        {
            if (_settled) return;
            _settled = true;
            ledger.Settle(provider, estimate, null, "", "", "", false, "");
        }
    }
}

/// <summary>Pauses an approach when too many of its calls fail: more than the set rate after the set number of calls.</summary>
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
