using System.ComponentModel.DataAnnotations;

namespace ID_Indetails.api.Configuration.Options;

/// <summary>
/// How Lead Search runs (docs/lead-search.md): its caps, the models of each step, how far each tool loop may go, and the
/// estimates its holds and its estimate before a search use. The estimates come from the Stage 0 pilot.
/// </summary>
public sealed class LeadSearchOptions
{
    public const string SectionName = "LeadSearch";

    /// <summary>Whether the worker runs searches. Off in tests, which run them by hand.</summary>
    public bool Enabled { get; init; } = true;

    [Range(0.5, 100)]
    public decimal SearchCapUsd { get; init; } = 10m;

    [Range(1, 1000)]
    public decimal MonthCapUsd { get; init; } = 70m;

    /// <summary>The most one deeper look may spend.</summary>
    [Range(0.1, 20)]
    public decimal DeeperLookCapUsd { get; init; } = 2m;

    public LeadSearchModels Models { get; init; } = new();

    [Range(1, 50)]
    public int ExaNumResults { get; init; } = 10;

    [Range(500, 20000)]
    public int ExaTextMaxCharacters { get; init; } = 4000;

    [Range(1, 50)]
    public int TriageBatchSize { get; init; } = 10;

    [Range(500, 8000)]
    public int TriageMaxTokens { get; init; } = 2000;

    /// <summary>How far back a search looks for signals; tenders that are still open are kept whatever their date.</summary>
    [Range(30, 1095)]
    public int SignalWindowDays { get; init; } = 365;

    [Range(30, 1095)]
    public int TenderWindowDays { get; init; } = 180;

    public LeadSearchLoop ApproachA { get; init; } = new() { MaxSearches = 3, MaxFetches = 2, MaxFetchTokens = 8000, MaxTokens = 16000, MaxRoundTrips = 4 };

    public LeadSearchLoop Check { get; init; } = new() { MaxSearches = 0, MaxFetches = 2, MaxFetchTokens = 8000, MaxTokens = 8000, MaxRoundTrips = 3 };

    public LeadSearchLoop DeeperLook { get; init; } = new() { MaxSearches = 4, MaxFetches = 3, MaxFetchTokens = 8000, MaxTokens = 16000, MaxRoundTrips = 5 };

    public LeadSearchEstimates Estimates { get; init; } = new();

    /// <summary>What is missing or malformed; null when it can be used.</summary>
    public string? Problem()
        => SearchCapUsd > MonthCapUsd ? "LeadSearch:SearchCapUsd can't be above LeadSearch:MonthCapUsd."
            : DeeperLookCapUsd > MonthCapUsd ? "LeadSearch:DeeperLookCapUsd can't be above LeadSearch:MonthCapUsd."
            : string.IsNullOrWhiteSpace(Models.Triage) || string.IsNullOrWhiteSpace(Models.Check) || string.IsNullOrWhiteSpace(Models.Search)
                ? "LeadSearch:Models needs a model for each step."
            : Models.Effort is not (null or "low" or "medium" or "high") ? "LeadSearch:Models:Effort must be low, medium or high."
            : new[] { ApproachA, Check, DeeperLook }.Any(l => !l.IsValid()) ? "LeadSearch has a tool loop with a negative or zero limit."
            : Estimates.IsValid() ? null
            : "LeadSearch:Estimates must all be above zero.";
}

/// <summary>Haiku triages; Opus checks pages, runs approach A and the deeper look.</summary>
public sealed class LeadSearchModels
{
    public string Triage { get; init; } = "claude-haiku-5-5";

    public string Check { get; init; } = "claude-opus-5-5";

    public string Search { get; init; } = "claude-opus-5-5";

    public string? Effort { get; init; } = "medium";
}

/// <summary>How far one tool loop may go: web searches, web fetches, a fetched page's length, the reply, round trips.</summary>
public sealed class LeadSearchLoop
{
    public int MaxSearches { get; init; }

    public int MaxFetches { get; init; }

    public int MaxFetchTokens { get; init; }

    public int MaxTokens { get; init; }

    public int MaxRoundTrips { get; init; }

    public bool IsValid() => MaxSearches >= 0 && MaxFetches >= 0 && MaxFetchTokens > 0 && MaxTokens > 0 && MaxRoundTrips > 0;
}

/// <summary>
/// What each step is expected to cost, in USD; an Exa search costs <c>Research:Prices:ExaSearchUsd</c>. The per-call
/// figures are what a call typically costs, used for the estimate shown before a search; the per-trip figures are what a
/// round trip may cost at worst, held under the caps before it goes.
/// </summary>
public sealed class LeadSearchEstimates
{
    public decimal TriageBatchUsd { get; init; } = 0.002m;

    /// <summary>Held per triage call: a batch at its longest.</summary>
    public decimal TriageTripUsd { get; init; } = 0.01m;

    /// <summary>The pilot: $0.30 to $0.95 an objective on the lean settings.</summary>
    public decimal ApproachAObjectiveUsd { get; init; } = 0.45m;

    /// <summary>The pilot's dearest round trip read about 180,000 tokens on the lean settings.</summary>
    public decimal ApproachATripUsd { get; init; } = 1.10m;

    /// <summary>The pilot: $0.07 to $0.43 a page, $0.14 on average.</summary>
    public decimal CheckUsd { get; init; } = 0.14m;

    public decimal CheckTripUsd { get; init; } = 0.40m;

    /// <summary>Never measured: the pilot's Claude search cost, as a step of its own.</summary>
    public decimal DeeperLookUsd { get; init; } = 0.50m;

    public decimal DeeperLookTripUsd { get; init; } = 1.10m;

    public bool IsValid()
        => new[] { TriageBatchUsd, TriageTripUsd, ApproachAObjectiveUsd, ApproachATripUsd, CheckUsd, CheckTripUsd, DeeperLookUsd, DeeperLookTripUsd }
            .All(x => x > 0);
}
