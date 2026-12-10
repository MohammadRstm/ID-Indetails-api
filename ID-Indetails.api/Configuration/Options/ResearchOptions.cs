using System.ComponentModel.DataAnnotations;
using ID_Indetails.api.Business.Proton;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Configuration.Options;

/// <summary>
/// The providers the research services share (docs/research.md): one Exa key, an Anthropic key per service (each from its
/// own Console workspace, so each has its own spend limit), and the prices calls are costed at. The keys come from user
/// secrets locally and from <c>Research__Exa__ApiKey</c> and <c>Research__AnthropicKeys__LeadSearch</c> in production;
/// they are never stored in the database or logged.
/// </summary>
public sealed class ResearchOptions
{
    public const string SectionName = "Research";

    public ExaOptions Exa { get; init; } = new();

    public ResearchAnthropicKeys AnthropicKeys { get; init; } = new();

    public ResearchPrices Prices { get; init; } = new();

    /// <summary>How long one Anthropic call may take: a check that fetches a long page can take minutes.</summary>
    [Range(10, 900)]
    public int ModelTimeoutSeconds { get; init; } = 300;

    /// <summary>What is missing or malformed; null when it can be used.</summary>
    public string? Problem()
        => Exa.Enabled && string.IsNullOrWhiteSpace(Exa.ApiKey) ? "Research:Exa:ApiKey must be set when Research:Exa is enabled."
            : !Uri.TryCreate(Exa.BaseUrl, UriKind.Absolute, out var exa) || (exa.Scheme != Uri.UriSchemeHttps && !exa.IsLoopback)
                ? "Research:Exa:BaseUrl must be an https URL."
            : Prices.Models.Any(m => !m.Value.IsValid()) ? "Research:Prices:Models has a negative price."
            : null;

    /// <summary>The service's Anthropic key; empty when none is set.</summary>
    public string AnthropicKeyFor(ResearchService service) => service switch
    {
        ResearchService.LeadSearch => AnthropicKeys.LeadSearch,
        _ => string.Empty,
    };
}

/// <summary>Exa, the search provider (exa.ai). Off unless switched on with a key.</summary>
public sealed class ExaOptions
{
    public bool Enabled { get; init; }

    /// <summary>**Secret.** The Exa API key, from an account with auto top-up off.</summary>
    public string ApiKey { get; init; } = string.Empty;

    public string BaseUrl { get; init; } = "https://api.exa.ai";

    [Range(5, 180)]
    public int TimeoutSeconds { get; init; } = 60;
}

/// <summary>**Secrets.** One Anthropic key per research service.</summary>
public sealed class ResearchAnthropicKeys
{
    public string LeadSearch { get; init; } = string.Empty;
}

/// <summary>
/// What research calls are costed at, in USD. Per model, per million tokens; cache reads and writes are priced on their
/// own. A web search adds its fee; a web fetch costs only its tokens. Exa reports each search's cost, and
/// <see cref="ExaSearchUsd"/> stands in when it doesn't.
/// </summary>
public sealed class ResearchPrices
{
    public Dictionary<string, ResearchModelPrice> Models { get; init; } = new(StringComparer.Ordinal);

    [Range(0, 10)]
    public decimal WebSearchUsd { get; init; } = 0.01m;

    [Range(0, 10)]
    public decimal ExaSearchUsd { get; init; } = 0.007m;

    /// <summary>The model's rate card; null when it has no price, so it can't be used.</summary>
    public ProtonTokenPrices? For(string model)
        => Models.TryGetValue(model, out var price)
            ? new ProtonTokenPrices(price.InputPerMillion, price.OutputPerMillion, price.CacheReadPerMillion, price.CacheWritePerMillion)
            : null;
}

public sealed class ResearchModelPrice
{
    public decimal InputPerMillion { get; init; }

    public decimal OutputPerMillion { get; init; }

    public decimal CacheReadPerMillion { get; init; }

    public decimal CacheWritePerMillion { get; init; }

    public bool IsValid() => InputPerMillion >= 0 && OutputPerMillion >= 0 && CacheReadPerMillion >= 0 && CacheWritePerMillion >= 0;
}
