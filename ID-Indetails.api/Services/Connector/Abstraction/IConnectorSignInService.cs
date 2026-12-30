using ID_Indetails.api.Business.Connector;
using ID_Indetails.api.DTO.Request.Connector;
using ID_Indetails.api.DTO.Response.Connector;

namespace ID_Indetails.api.Services.Connector.Abstraction;

/// <summary>What an app sends to swap a code, or a renewal key, for keys.</summary>
public sealed record ConnectorKeysRequest(
    string? ClientId,
    string? ClientSecret,
    string? GrantType,
    string? Code,
    string? RedirectUri,
    string? CodeVerifier,
    string? RefreshToken);

/// <summary>The keys, or the OAuth error in their place.</summary>
public sealed record ConnectorKeysResult(ConnectorKeysResponse? Keys, string? Error);

/// <summary>Connecting Claude and ChatGPT to Hourline (docs/connector.md, "Signing in"), and a person's own connections.</summary>
public interface IConnectorSignInService
{
    /// <summary>
    /// Where a browser an app sent here goes: to Hourline's page that asks the person, back to the app with an error, or, for
    /// an app or address this server doesn't know, to that same page saying so. It never goes to an unknown address.
    /// </summary>
    string PageFor(ConnectorAuthorizeRequest request);

    /// <summary>The app asking, to name it. Not found when it isn't one set up here.</summary>
    ConnectorAppResponse DescribeApp(string clientId);

    /// <summary>The person's answer; the address their browser takes back to the app.</summary>
    ConnectorAnswerResponse Answer(long userId, AllowConnectorAppRequest request);

    Task<ConnectorKeysResult> IssueKeysAsync(ConnectorKeysRequest request, CancellationToken cancellationToken = default);

    /// <summary>The person's connected apps, the last used first.</summary>
    Task<IReadOnlyList<ConnectorConnectionResponse>> ListAsync(long userId, CancellationToken cancellationToken = default);

    /// <summary>Ends one of the person's connections: the app's very next call is refused.</summary>
    Task EndAsync(long userId, Guid connectionId, CancellationToken cancellationToken = default);
}
