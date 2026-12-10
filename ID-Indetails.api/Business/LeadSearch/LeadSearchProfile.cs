using System.Text;
using System.Text.Json;
using ID_Indetails.api.Models;

namespace ID_Indetails.api.Business.LeadSearch;

/// <summary>A market the company works in: its two-letter country code, its name, and the languages searched there.</summary>
public sealed record LeadMarket(string Code, string Name, IReadOnlyList<string> Languages);

/// <summary>
/// The company profile every search is given (<see cref="LeadSearchSettings"/>). It says what the company offers and
/// where, and never holds client names, money, contacts or the company's own name, since the providers receive it.
/// </summary>
public sealed record LeadSearchProfile(
    string Description,
    IReadOnlyList<string> Services,
    IReadOnlyList<string> ProjectTypes,
    IReadOnlyList<LeadMarket> Markets,
    IReadOnlyList<string> IdealClients,
    IReadOnlyList<string> Exclusions,
    IReadOnlyList<string> Signals)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static LeadSearchProfile From(LeadSearchSettings settings) => new(
        settings.Description,
        List<string>(settings.Services),
        List<string>(settings.ProjectTypes),
        List<LeadMarket>(settings.Markets),
        List<string>(settings.IdealClients),
        List<string>(settings.Exclusions),
        List<string>(settings.Signals));

    public IReadOnlyList<string> MarketCodes => Markets.Select(m => m.Code).ToList();

    public string MarketName(string? code) => Markets.FirstOrDefault(m => m.Code == code)?.Name ?? code ?? "";

    /// <summary>The market's code when <paramref name="code"/> is one of the company's markets, else null.</summary>
    public string? MarketOf(string? code)
    {
        var upper = code?.Trim().ToUpperInvariant();
        return Markets.Any(m => m.Code == upper) ? upper : null;
    }

    public string ToPromptText()
    {
        var text = new StringBuilder();
        text.AppendLine($"What the company does: {Description}");
        text.AppendLine($"Services: {string.Join(", ", Services)}");
        text.AppendLine($"Project types: {string.Join(", ", ProjectTypes)}");
        text.AppendLine("Markets: " + string.Join("; ", Markets.Select(m => $"{m.Name} ({m.Code}), searched in {string.Join(", ", m.Languages)}")));
        text.AppendLine($"Clients it looks for: {string.Join("; ", IdealClients)}");
        text.AppendLine($"Not wanted: {string.Join("; ", Exclusions)}");
        text.Append($"Signs of work: {string.Join("; ", Signals)}");
        return text.ToString();
    }

    private static IReadOnlyList<T> List<T>(string json)
        => string.IsNullOrWhiteSpace(json) ? [] : JsonSerializer.Deserialize<List<T>>(json, Json) ?? [];
}
