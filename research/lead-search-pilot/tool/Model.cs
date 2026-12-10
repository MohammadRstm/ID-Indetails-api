using System.Text.Json;
using System.Text.Json.Serialization;

namespace LeadSearchPilot;

public static class Json
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static readonly JsonSerializerOptions Indented = new(Options) { WriteIndented = true };
}

/// <summary>The query dataset: <c>data/queries.json</c>.</summary>
public sealed class QueryFile
{
    /// <summary>Requests, signals and social posts must be published on or after this day.</summary>
    public string SignalsSince { get; set; } = "2025-12-01";

    /// <summary>Tenders must still be open, or published on or after this day.</summary>
    public string TendersSince { get; set; } = "2026-06-01";

    public List<Objective> Objectives { get; set; } = [];
    public List<WebsetSpec> Websets { get; set; } = [];

    public static QueryFile Load(string path) =>
        JsonSerializer.Deserialize<QueryFile>(File.ReadAllText(path), Json.Options)
        ?? throw new InvalidOperationException($"{path} is empty.");

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, Json.Indented) + "\n");

    public string WindowStart(Objective objective) => objective.Window == "tender" ? TendersSince : SignalsSince;
}

public sealed class Objective
{
    public string Id { get; set; } = "";

    /// <summary><c>ar</c>, <c>fr</c> or <c>en</c>.</summary>
    public string Language { get; set; } = "";

    public bool Dialect { get; set; }

    /// <summary>ISO 3166-1 alpha-2 code of the market.</summary>
    public string Market { get; set; } = "";

    public string? City { get; set; }
    public string Category { get; set; } = "";

    /// <summary>The intent we expect: explicit, indirect or prospect.</summary>
    public string Intent { get; set; } = "";

    /// <summary><c>signal</c> or <c>tender</c>: which time window applies.</summary>
    public string Window { get; set; } = "signal";

    public string Text { get; set; } = "";

    /// <summary>Social probes only: the platforms the search is limited to.</summary>
    public List<string>? Platforms { get; set; }

    /// <summary>Approach B's second query, written once by the <c>prepare</c> command and kept here.</summary>
    public string? Rewrite { get; set; }

    [JsonIgnore]
    public bool IsSocial => Platforms is { Count: > 0 };
}

public sealed class WebsetSpec
{
    public string Id { get; set; } = "";
    public List<string> Markets { get; set; } = [];
    public string Category { get; set; } = "";
    public string Query { get; set; } = "";
    public List<string> Criteria { get; set; } = [];
}

/// <summary>One result an approach returned, before any check. Kept under runs/, never committed.</summary>
public sealed class Candidate
{
    public string Approach { get; set; } = "";
    public string ObjectiveId { get; set; } = "";
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public string Snippet { get; set; } = "";

    /// <summary>What the provider said the page shows. Empty for plain search results.</summary>
    public string Claim { get; set; } = "";

    /// <summary>The provider's date for the page; for Exa, an estimate.</summary>
    public string? ProviderDate { get; set; }

    public string? Organisation { get; set; }
    public string? Country { get; set; }
}

/// <summary>A line of runs/&lt;run&gt;/log.jsonl: one provider call or one objective.</summary>
public sealed class LogEntry
{
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
    public string Approach { get; set; } = "";
    public string Step { get; set; } = "";
    public string ObjectiveId { get; set; } = "";
    public bool Ok { get; set; }
    public long Ms { get; set; }
    public decimal Usd { get; set; }
    public int Results { get; set; }
    public string? Error { get; set; }
}

public static class Labels
{
    public const string QualifiedExplicit = "qualified_explicit";
    public const string QualifiedIndirect = "qualified_indirect";
    public const string ProspectOnly = "prospect_only";
    public const string Irrelevant = "irrelevant";
    public const string Expired = "expired";
    public const string Unverifiable = "unverifiable";
    public const string Fabricated = "fabricated";

    public static readonly string[] All =
        [QualifiedExplicit, QualifiedIndirect, ProspectOnly, Irrelevant, Expired, Unverifiable, Fabricated];

    public static bool IsQualified(string label) => label is QualifiedExplicit or QualifiedIndirect;
}
