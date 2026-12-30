using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Services.Connector;

/// <summary>An app that may connect to Hourline, as set up on this server.</summary>
/// <param name="Client">What its keys are stored as.</param>
/// <param name="Name">As a person knows it.</param>
public sealed record ConnectorApp(RefreshTokenClient Client, string Name, ConnectorAppOptions Options);

public static class ConnectorApps
{
    /// <summary>The kinds of key that are a connection, not a sign-in to Hourline itself.</summary>
    public static readonly IReadOnlyList<RefreshTokenClient> Clients = [RefreshTokenClient.Claude, RefreshTokenClient.ChatGpt];

    public static string NameOf(RefreshTokenClient client) => client == RefreshTokenClient.ChatGpt ? "ChatGPT" : "Claude";

    /// <summary>What the app is recorded as: in its keys, and with every change made through it.</summary>
    public static string CodeOf(RefreshTokenClient client) => SnakeCaseEnum.ToDb(client);

    /// <summary>The app recorded as <paramref name="code"/>; null for anything else (a change made in Proton's own chat).</summary>
    public static RefreshTokenClient? Of(string? code)
        => Clients.Where(c => CodeOf(c) == code).Select(c => (RefreshTokenClient?)c).SingleOrDefault();

    /// <summary>The app with this id, when the connector is on and the app is set up.</summary>
    public static ConnectorApp? Find(this ConnectorOptions options, string? clientId)
        => options.Enabled && !string.IsNullOrEmpty(clientId)
            ? Clients.Select(options.App).SingleOrDefault(a => a.Options.IsSet && a.Options.ClientId == clientId)
            : null;

    public static ConnectorApp App(this ConnectorOptions options, RefreshTokenClient client)
        => new(client, NameOf(client), client == RefreshTokenClient.ChatGpt ? options.ChatGpt : options.Claude);
}
