using Microsoft.Extensions.Configuration;

namespace LeadSearchPilot;

/// <summary>
/// The pilot's settings: appsettings.json at the pilot's root, then the user secrets (the two keys), then environment
/// variables (Pilot__ExaApiKey and so on). Keys never live in a file inside the repository.
/// </summary>
public sealed class PilotSettings
{
    public string AnthropicApiKey { get; set; } = "";
    public string ExaApiKey { get; set; } = "";
    public string WebsiteBaseUrl { get; set; } = "";
    public string ExaBaseUrl { get; set; } = "https://api.exa.ai";
    public int Parallelism { get; set; } = 3;
    public ModelSettings Models { get; set; } = new();
    public CapSettings Caps { get; set; } = new();
    public ApproachASettings ApproachA { get; set; } = new();
    public ApproachBSettings ApproachB { get; set; } = new();
    public ApproachCSettings ApproachC { get; set; } = new();
    public ApproachDSettings ApproachD { get; set; } = new();
    public TriageSettings Triage { get; set; } = new();
    public VerifySettings Verify { get; set; } = new();
    public ScoringSettings Scoring { get; set; } = new();

    public static PilotSettings Load(string root)
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(root, "appsettings.json"), optional: false)
            .AddUserSecrets<PilotSettings>(optional: true)
            .AddEnvironmentVariables()
            .Build();
        var settings = new PilotSettings();
        configuration.GetSection("Pilot").Bind(settings);
        return settings;
    }
}

public sealed class ModelSettings
{
    public string Search { get; set; } = "claude-opus-5-5";
    public string Verify { get; set; } = "claude-opus-5-5";
    public string Light { get; set; } = "claude-haiku-5-5";
    public string Effort { get; set; } = "medium";
}

public sealed class CapSettings
{
    public decimal TotalUsd { get; set; } = 50m;
    public decimal AnthropicUsd { get; set; } = 27m;
    public decimal ExaUsd { get; set; } = 23m;
    public decimal PerObjectiveUsdA { get; set; } = 1m;
    public double MaxFailureRate { get; set; } = 0.3;
    public int MinCallsBeforeFailureCheck { get; set; } = 10;
}

public sealed class ApproachASettings
{
    public int MaxSearches { get; set; } = 5;
    public int MaxFetches { get; set; } = 4;
    public int MaxFetchTokens { get; set; } = 12000;
    public int MaxTokens { get; set; } = 16000;
    public int MaxRoundTrips { get; set; } = 4;

    /// <summary>The objectives A runs on; empty runs it on every objective.</summary>
    public List<string> Ids { get; set; } = [];
}

public sealed class ApproachBSettings
{
    public int NumResults { get; set; } = 10;
    public int TextMaxCharacters { get; set; } = 4000;
}

public sealed class ApproachCSettings
{
    public string Effort { get; set; } = "medium";
    public string HighEffort { get; set; } = "high";
    public List<string> HighEffortIds { get; set; } = [];
    public int PollSeconds { get; set; } = 5;
    public int TimeoutMinutes { get; set; } = 20;
}

public sealed class ApproachDSettings
{
    public int Count { get; set; } = 25;
    public int PollSeconds { get; set; } = 20;
    public int TimeoutMinutes { get; set; } = 45;
}

public sealed class TriageSettings
{
    public int BatchSize { get; set; } = 10;
}

public sealed class VerifySettings
{
    public int PerApproach { get; set; } = 30;
    public int Seed { get; set; } = 7;
    public int MaxFetchTokens { get; set; } = 8000;
    public int MaxTokens { get; set; } = 8000;
    public int MaxRoundTrips { get; set; } = 3;
}

public sealed class ScoringSettings
{
    public Dictionary<string, double> IntentWeights { get; set; } = new();
    public Dictionary<string, double> StageStrengths { get; set; } = new();
    public double FreshnessHalfLifeDays { get; set; } = 90;
    public double UnknownDateFreshness { get; set; } = 0.5;
}
