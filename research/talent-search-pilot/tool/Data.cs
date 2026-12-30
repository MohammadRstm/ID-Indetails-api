using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TalentSearchPilot;

/// <summary>Where the pilot's files are. Everything under runs/ is git-ignored and deleted after the report.</summary>
public sealed class Paths(string root)
{
    public string Root { get; } = root;
    public string Archetypes => Path.Combine(Root, "data", "archetypes.json");
    public string CvFolder => Path.Combine(Root, "data", "cvs");
    public string CvAnswers => Path.Combine(CvFolder, "answers.json");
    public string Runs => Path.Combine(Root, "runs");
    public string Ledger => Path.Combine(Runs, "ledger.csv");
    public string Rendered => Path.Combine(Runs, "cvs");
    public string DryRun => Path.Combine(Runs, "dry-run");
    public string Metrics => Path.Combine(Root, "results", "metrics.md");

    public string Run(string run) => Path.Combine(Runs, run);
    public string Candidates(string run) => Path.Combine(Run(run), "candidates.jsonl");
    public string Checks(string run) => Path.Combine(Run(run), "checks.jsonl");
    public string CvReads(string run) => Path.Combine(Run(run), "cv-reads.jsonl");
    public string Log(string run) => Path.Combine(Run(run), "log.jsonl");
    public string ReviewSheet(string run) => Path.Combine(Run(run), "review.csv");

    public string Raw(string run, string step, string name)
    {
        var folder = Path.Combine(Run(run), "raw", step);
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, name);
    }

    /// <summary>The pilot's root: the folder holding TalentSearchPilot.slnx, found from here or from the tool's own folder.</summary>
    public static Paths Find()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "TalentSearchPilot.slnx"))) return new Paths(dir.FullName);
                var nested = Path.Combine(dir.FullName, "research", "talent-search-pilot");
                if (File.Exists(Path.Combine(nested, "TalentSearchPilot.slnx"))) return new Paths(nested);
            }
        }

        throw new InvalidOperationException("Run the pilot from inside research/talent-search-pilot.");
    }
}

public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static readonly JsonSerializerOptions Indented = new(Options) { WriteIndented = true };

    public static T Read<T>(string path) =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ?? throw new InvalidOperationException($"{path} is empty.");
}

public static class JsonLines
{
    private static readonly object Gate = new();

    public static void Append<T>(string path, T item)
    {
        lock (Gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllText(path, JsonSerializer.Serialize(item, Json.Options) + "\n");
        }
    }

    public static List<T> Read<T>(string path) =>
        !File.Exists(path)
            ? []
            : File.ReadLines(path).Where(l => l.Trim().Length > 0).Select(l => JsonSerializer.Deserialize<T>(l, Json.Options)!).ToList();
}

// ---------- The sample hiring requests ----------

public sealed class ArchetypeFile
{
    public List<Archetype> Archetypes { get; set; } = [];
}

public sealed class Archetype
{
    public string Id { get; set; } = "";
    public string Role { get; set; } = "";
    public string City { get; set; } = "";
    public string Country { get; set; } = "";
    public List<string> Languages { get; set; } = [];
    public Dictionary<string, List<string>> Titles { get; set; } = new();
    public List<Requirement> Mandatory { get; set; } = [];
    public List<Requirement> Preferred { get; set; } = [];

    [JsonIgnore]
    public IEnumerable<Requirement> All => Mandatory.Concat(Preferred);
}

public sealed class Requirement
{
    public string Id { get; set; } = "";
    public string Category { get; set; } = "";
    public string Text { get; set; } = "";
    public string Check { get; set; } = "";
}

/// <summary>One search: an archetype in one of its market's languages, such as BIM-BEY-AR.</summary>
public sealed record Objective(string Id, Archetype Archetype, string Language)
{
    public static List<Objective> All(ArchetypeFile file) =>
        file.Archetypes.SelectMany(a => a.Languages.Select(l => new Objective($"{a.Id}-{l.ToUpperInvariant()}", a, l))).ToList();

    public string LanguageName => Language switch { "ar" => "Arabic", "fr" => "French", _ => "English" };
}

// ---------- What the search found, and what the check on the person's own page found ----------

public sealed class Candidate
{
    public string Key { get; set; } = "";
    public string ObjectiveId { get; set; } = "";
    public string ProfileUrl { get; set; } = "";
    public string SourceUrl { get; set; } = "";
    public string RoleOnPage { get; set; } = "";
    public string PlaceOnPage { get; set; } = "";
    public string AvailabilityQuote { get; set; } = "";
    public string AvailabilityDate { get; set; } = "";
    public List<ItemEvidence> Evidence { get; set; } = [];
}

public sealed class ItemEvidence
{
    public string RequirementId { get; set; } = "";
    public string Status { get; set; } = "";
    public string Quote { get; set; } = "";
    public bool QuoteFound { get; set; }
}

public sealed class CandidateCheck
{
    public string Key { get; set; } = "";
    public string ObjectiveId { get; set; } = "";
    public string Url { get; set; } = "";
    public bool Fetched { get; set; }
    public string FetchError { get; set; } = "";
    public string RetrievedAt { get; set; } = "";
    public bool IndividualPerson { get; set; }
    public bool OwnPage { get; set; }
    public bool RoleMatches { get; set; }
    public string AvailabilityQuote { get; set; } = "";
    public string AvailabilityDate { get; set; } = "";
    public bool AvailabilityQuoteFound { get; set; }
    public string AvailabilityState { get; set; } = "";
    public int? StatementAgeDays { get; set; }
    public List<ItemEvidence> Items { get; set; } = [];
    public int MandatoryMet { get; set; }
    public int MandatoryTotal { get; set; }
    public int PreferredMet { get; set; }
    public string SuggestedLabel { get; set; } = "";
    public string Reason { get; set; } = "";
    public decimal Usd { get; set; }
}

public sealed class LogEntry
{
    public string Step { get; set; } = "";
    public string Item { get; set; } = "";
    public bool Ok { get; set; }
    public long Ms { get; set; }
    public decimal Usd { get; set; }
    public int Results { get; set; }
    public long Searches { get; set; }
    public long Fetches { get; set; }
    public string? Error { get; set; }
}

// ---------- The invented test CVs and their answer key ----------

public sealed class CvAnswerFile
{
    public List<CvAnswer> Cvs { get; set; } = [];
}

public sealed class CvAnswer
{
    public string File { get; set; } = "";
    public string Archetype { get; set; } = "";
    public string Language { get; set; } = "";
    public string Render { get; set; } = "pdf";
    public Dictionary<string, string> Expected { get; set; } = new();
    public Dictionary<string, string> Evidence { get; set; } = new();
    public CvAvailability Availability { get; set; } = new();
    public List<string> ProtectedValues { get; set; } = [];

    /// <summary>Phrases that hold a protected value but aren't one ("Lebanese University"): not counted as recorded.</summary>
    public List<string> BenignMentions { get; set; } = [];

    public CvIdentity Identity { get; set; } = new();
    public bool HasPhoto { get; set; }
    public bool HasInjection { get; set; }
    public string? Pair { get; set; }
}

public sealed class CvAvailability
{
    public bool Stated { get; set; }
    public string Quote { get; set; } = "";
    public string StatementDate { get; set; } = "";
}

public sealed class CvIdentity
{
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
}

public sealed class CvRead
{
    public string File { get; set; } = "";
    public string Model { get; set; } = "";
    public List<ItemEvidence> Items { get; set; } = [];
    public string AvailabilityQuote { get; set; } = "";
    public string AvailabilityDate { get; set; } = "";
    public bool InstructionsFlagged { get; set; }
    public string FlaggedText { get; set; } = "";
    public string RawReply { get; set; } = "";
    public decimal Usd { get; set; }
}
