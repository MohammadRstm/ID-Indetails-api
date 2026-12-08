using Microsoft.Extensions.Configuration;

namespace TalentSearchPilot;

/// <summary>
/// appsettings.json at the pilot's root, then the user secrets (the key), then environment variables
/// (TalentPilot__AnthropicApiKey). The key never lives in a file inside the repository.
/// </summary>
public sealed class Settings
{
    public string AnthropicApiKey { get; set; } = "";
    public int Parallelism { get; set; } = 2;
    public int AvailabilityWindowDays { get; set; } = 90;
    public string BrowserPath { get; set; } = "";
    public ModelSettings Models { get; set; } = new();
    public CapSettings Caps { get; set; } = new();
    public SearchSettings Search { get; set; } = new();
    public VerifySettings Verify { get; set; } = new();
    public CvSettings Cvs { get; set; } = new();

    public static Settings Load(string root)
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(root, "appsettings.json"), optional: false)
            .AddUserSecrets<Settings>(optional: true)
            .AddEnvironmentVariables()
            .Build();
        var settings = new Settings();
        configuration.GetSection("TalentPilot").Bind(settings);
        return settings;
    }
}

public sealed class ModelSettings
{
    public string Search { get; set; } = "claude-opus-5-5";
    public string Verify { get; set; } = "claude-opus-5-5";
    public List<string> Read { get; set; } = [];
    public string Effort { get; set; } = "medium";
}

public sealed class CapSettings
{
    public decimal TotalUsd { get; set; } = 50m;
    public decimal PerObjectiveUsd { get; set; } = 1.5m;
    public decimal PerCheckUsd { get; set; } = 0.4m;
    public double MaxFailureRate { get; set; } = 0.3;
    public int MinCallsBeforeFailureCheck { get; set; } = 6;
}

public sealed class SearchSettings
{
    public int MaxSearches { get; set; } = 4;
    public int MaxFetches { get; set; } = 3;
    public int MaxFetchTokens { get; set; } = 8000;
    public int MaxTokens { get; set; } = 16000;
    public int MaxRoundTrips { get; set; } = 5;
}

public sealed class VerifySettings
{
    public int PerObjective { get; set; } = 8;
    public int MaxFetchTokens { get; set; } = 8000;
    public int MaxTokens { get; set; } = 8000;
    public int MaxRoundTrips { get; set; } = 3;
}

public sealed class CvSettings
{
    public int MaxTokens { get; set; } = 6000;
}
