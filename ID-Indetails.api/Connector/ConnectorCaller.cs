using System.Security.Claims;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Services.Connector;

namespace ID_Indetails.api.Connector;

/// <summary>Who a call is from: the person, and the connection of theirs it came through.</summary>
public sealed record ConnectorCaller(ClaimsPrincipal Principal, long UserId, Guid ConnectionId, RefreshTokenClient App)
{
    /// <summary>From the claims the connector's own sign-in set (<see cref="Authorization.ConnectorBearer"/>).</summary>
    public static ConnectorCaller Of(ClaimsPrincipal? principal) => new(
        principal ?? throw new InvalidOperationException("The connector was called with nobody signed in."),
        long.Parse(Claim(principal, AuthClaimTypes.UserId)),
        Guid.Parse(Claim(principal, AuthClaimTypes.ConnectionId)),
        ConnectorApps.Of(Claim(principal, AuthClaimTypes.ConnectorApp)) ?? throw new InvalidOperationException("The key names no known app."));

    private static string Claim(ClaimsPrincipal principal, string type)
        => principal.FindFirst(type)?.Value ?? throw new InvalidOperationException($"The connector's key has no {type}.");
}
