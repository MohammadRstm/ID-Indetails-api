namespace ID_Indetails.api.DTO.Request.Connector;

/// <summary>
/// A person's answer to Claude or ChatGPT asking to connect. Everything but the answer is what the app sent with them,
/// handed back as it came: the server checks all of it again.
/// </summary>
public sealed record AllowConnectorAppRequest
{
    /// <summary>False refuses: the app is told so, and nothing is connected.</summary>
    public bool Allow { get; init; }

    public string ClientId { get; init; } = string.Empty;

    public string RedirectUri { get; init; } = string.Empty;

    public string ResponseType { get; init; } = string.Empty;

    public string CodeChallenge { get; init; } = string.Empty;

    public string CodeChallengeMethod { get; init; } = string.Empty;

    public string? Resource { get; init; }

    public string? State { get; init; }
}
