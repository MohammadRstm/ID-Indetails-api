using System.Text.Json.Serialization;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Response.Connector;

/// <summary>The app asking to connect, to name on the page where the person answers.</summary>
public sealed record ConnectorAppResponse(string Name);

/// <summary>Where the person's browser goes next: back to the app, with the answer.</summary>
public sealed record ConnectorAnswerResponse(string RedirectTo);

/// <summary>An app the caller connected.</summary>
/// <param name="LastUsedAt">When it last renewed its key, which it does at least every quarter of an hour while in use.</param>
public sealed record ConnectorConnectionResponse(Guid Id, RefreshTokenClient App, string Name, DateTime ConnectedAt, DateTime LastUsedAt);

/// <summary>
/// A sensitive change asked for in Claude or ChatGPT, as its card shows it: in the chat, and on its page in Hourline.
/// </summary>
/// <param name="App">Where it was asked for.</param>
/// <param name="Reach">Who it affects or tells ("23 people in Design").</param>
/// <param name="Check">What the person looks at before they confirm: an amount, a name, an address.</param>
/// <param name="Message">What came of it, or why it couldn't be confirmed just now.</param>
/// <param name="Link">While it waits, its page in Hourline; once done, where the result shows, when it has a place.</param>
public sealed record ConnectorChangeResponse(
    Guid Id,
    string App,
    string Title,
    IReadOnlyList<ConnectorChangeLine> Changes,
    string? Note,
    string? Reach,
    string? Check,
    bool Irreversible,
    ProtonActionStatus Status,
    string? Message,
    string? Link);

/// <param name="Before">Empty for something new.</param>
public sealed record ConnectorChangeLine(string Label, string? Before, string After);

/// <summary>The keys an app gets, in the shape OAuth 2.1 fixes.</summary>
public sealed record ConnectorKeysResponse(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("token_type")] string TokenType,
    [property: JsonPropertyName("expires_in")] int ExpiresIn,
    [property: JsonPropertyName("refresh_token")] string RefreshToken,
    [property: JsonPropertyName("scope")] string Scope);

/// <summary>Why an app gets no keys, in the shape OAuth 2.1 fixes: the one answer that isn't the API's own error contract.</summary>
public sealed record ConnectorKeysError([property: JsonPropertyName("error")] string Error);
