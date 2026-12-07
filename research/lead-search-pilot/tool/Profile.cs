using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LeadSearchPilot;

/// <summary>
/// The public profile every approach is given. It describes the company without naming it, and holds no client
/// names, money, contacts or project descriptions (plan, section 3).
/// </summary>
public sealed class Profile
{
    public string Description { get; set; } = "";
    public List<string> Services { get; set; } = [];
    public List<string> ProjectTypes { get; set; } = [];
    public List<Market> Markets { get; set; } = [];
    public List<string> IdealClients { get; set; } = [];
    public List<string> Exclusions { get; set; } = [];
    public List<string> Signals { get; set; } = [];

    /// <summary>Where the services and project types came from: the public website, or the assumptions only.</summary>
    public string Source { get; set; } = "";

    public static Profile Load(string path) =>
        JsonSerializer.Deserialize<Profile>(File.ReadAllText(path), Json.Options)
        ?? throw new InvalidOperationException($"{path} is empty.");

    public string MarketName(string code) => Markets.FirstOrDefault(m => m.Code == code)?.Name ?? code;

    public string ToPromptText()
    {
        var text = new StringBuilder();
        text.AppendLine(Description);
        text.AppendLine("Services: " + string.Join("; ", Services) + ".");
        text.AppendLine("Project types: " + string.Join(", ", ProjectTypes) + ".");
        text.AppendLine("Markets: " + string.Join(", ", Markets.Select(m => m.Name)) + ".");
        text.AppendLine("Good clients: " + string.Join("; ", IdealClients) + ".");
        text.AppendLine("Not wanted: " + string.Join("; ", Exclusions) + ".");
        text.AppendLine("Signals that make an opportunity: " + string.Join("; ", Signals) + ".");
        return text.ToString();
    }
}

public sealed class Market
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public List<string> Languages { get; set; } = [];
}

/// <summary>
/// Builds data/profile.json from the committed assumptions and, when the public website's address is set, the
/// website's public services and project types. Client names and descriptions from the website are never kept.
/// </summary>
public static partial class ProfileBuilder
{
    public static async Task<Profile> Build(PilotPaths paths, PilotSettings settings, CancellationToken ct)
    {
        var profile = Profile.Load(paths.ProfileAssumptions);
        profile.Source = "assumptions only: the public website has not been read";
        if (string.IsNullOrWhiteSpace(settings.WebsiteBaseUrl)) return profile;

        using var http = new HttpClient { BaseAddress = new Uri(settings.WebsiteBaseUrl.TrimEnd('/') + "/api/public/website/"), Timeout = TimeSpan.FromSeconds(30) };
        var services = await GetArray(http, "services", ct);
        var projects = await GetArray(http, "projects", ct);

        var serviceTitles = services
            .Select(s => s.TryGetProperty("title", out var t) ? Scrub(t.GetString() ?? "") : "")
            .Where(t => t.Length > 0)
            .ToList();
        if (serviceTitles.Count > 0) profile.Services = serviceTitles.Union(profile.Services, StringComparer.OrdinalIgnoreCase).ToList();

        var types = projects
            .Select(p => p.TryGetProperty("typeLabel", out var t) ? (t.GetString() ?? "").Trim().ToLowerInvariant() : "")
            .Where(t => t.Length > 0)
            .GroupBy(t => t)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .ToList();
        if (types.Count > 0) profile.ProjectTypes = types.Union(profile.ProjectTypes, StringComparer.OrdinalIgnoreCase).ToList();

        profile.Source = $"assumptions, plus {serviceTitles.Count} services and {projects.Count} published projects' types from the public website";
        return profile;
    }

    private static async Task<List<JsonElement>> GetArray(HttpClient http, string path, CancellationToken ct)
    {
        var text = await http.GetStringAsync(path, ct);
        using var document = JsonDocument.Parse(text);
        return document.RootElement.ValueKind == JsonValueKind.Array
            ? document.RootElement.EnumerateArray().Select(e => e.Clone()).ToList()
            : [];
    }

    /// <summary>Removes the company's own name, which never goes to a provider.</summary>
    public static string Scrub(string text) => CompanyName().Replace(text, "the company").Trim();

    [GeneratedRegex(@"\bid[\s\-_]*in[\s\-_]*details\b|\bhourline\b", RegexOptions.IgnoreCase)]
    private static partial Regex CompanyName();
}
