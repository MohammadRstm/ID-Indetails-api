using System.ComponentModel.DataAnnotations;

namespace ID_Indetails.api.Configuration.Options;

/// <summary>
/// The connector: Hourline from inside Claude and ChatGPT (docs/connector.md). Off unless <see cref="Enabled"/>. The two
/// apps' secrets are secrets: user secrets or environment only.
/// </summary>
public sealed class ConnectorOptions : IValidatableObject
{
    public const string SectionName = "Connector";

    /// <summary>Where the server itself answers, under <see cref="PublicUrl"/>.</summary>
    public const string Path = "/mcp";

    public bool Enabled { get; init; }

    /// <summary>The connector's own public https address, with no path ("https://mcp.example.com"): what the apps are given, followed by /mcp.</summary>
    public string PublicUrl { get; init; } = string.Empty;

    /// <summary>A connection ends this many days after it was last used.</summary>
    [Range(1, 90)]
    public int RenewalKeyDays { get; init; } = 30;

    /// <summary>How long a used renewal key is still answered: an app may ask twice at once, or lose the first answer.</summary>
    [Range(0, 900)]
    public int ReplayGraceSeconds { get; init; } = 300;

    public ConnectorAppOptions Claude { get; init; } = new();

    public ConnectorAppOptions ChatGpt { get; init; } = new();

    /// <summary>The address without a trailing slash: the issuer of the connector's keys.</summary>
    public string Issuer => PublicUrl.TrimEnd('/');

    /// <summary>The server's address, which its keys are for and nothing else's are.</summary>
    public string Resource => Issuer + Path;

    /// <summary>What stops it being switched on, so the API refuses to start instead of failing on the first connection.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!Enabled)
        {
            yield break;
        }

        if (!Uri.TryCreate(PublicUrl, UriKind.Absolute, out var url) || url.AbsolutePath != "/" || url.Query.Length > 0
            || !(url.Scheme == Uri.UriSchemeHttps || url.IsLoopback))
        {
            yield return new("Connector:PublicUrl must be the connector's https address, with no path.");
        }

        ConnectorAppOptions[] set = [.. new[] { Claude, ChatGpt }.Where(a => a.IsSet)];
        if (set.Length == 0)
        {
            yield return new("Connector:Claude or Connector:ChatGpt needs its ClientId and ClientSecret.");
        }

        if (set.Any(a => a.ClientSecret.Length < ConnectorAppOptions.MinSecretLength))
        {
            yield return new($"Each connector ClientSecret must be at least {ConnectorAppOptions.MinSecretLength} characters.");
        }

        if (set.Select(a => a.ClientId).Distinct(StringComparer.Ordinal).Count() < set.Length)
        {
            yield return new("Claude and ChatGPT need a different ClientId each.");
        }
    }
}

/// <summary>One app that may connect, set up by hand on both sides. Without an id and a secret it can't.</summary>
public sealed class ConnectorAppOptions
{
    public const int MinSecretLength = 32;

    public string ClientId { get; init; } = string.Empty;

    public string ClientSecret { get; init; } = string.Empty;

    /// <summary>
    /// The only addresses a person is sent back to, exactly as written. One ending in "/" stands for the addresses with one
    /// more part after it: ChatGPT gives every connector its own.
    /// </summary>
    public string[] ReturnAddresses { get; init; } = [];

    /// <summary>
    /// Whether a sensitive change is confirmed on the card in the chat. Off, the card only links to the same change in
    /// Hourline: for an app that turns out to show the card's confirm code to its AI.
    /// </summary>
    public bool ConfirmInChat { get; init; } = true;

    /// <summary>
    /// Whether the app is given every tool the person may use. Off, it gets the most used ones and a few that find and run
    /// the rest: for an app that loads every tool into every chat.
    /// </summary>
    public bool AllTools { get; init; }

    public bool IsSet => ClientId.Length > 0 && ClientSecret.Length > 0;
}
