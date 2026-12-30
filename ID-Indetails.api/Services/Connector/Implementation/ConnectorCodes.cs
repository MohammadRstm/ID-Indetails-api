using System.Collections.Concurrent;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Common.Implementation;

namespace ID_Indetails.api.Services.Connector.Implementation;

/// <summary>A person's yes to one app, waiting for that app to collect it.</summary>
public sealed record ConnectorGrant(long UserId, RefreshTokenClient App, string RedirectUri, string CodeChallenge);

/// <summary>
/// The one-time codes an app swaps for its keys right after a person allows it. Each lives a minute and works once, so
/// they are kept in memory (the API runs as one process): a restart in that minute only means signing in again.
/// </summary>
public sealed class ConnectorCodes(IClock clock)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<string, (ConnectorGrant Grant, DateTime ExpiresAt)> _waiting = new();

    public string New(ConnectorGrant grant)
    {
        var now = clock.UtcNow;
        foreach (var lapsed in _waiting.Where(c => c.Value.ExpiresAt <= now))
        {
            _waiting.TryRemove(lapsed.Key, out _);
        }

        var code = SecureTokens.NewToken();
        _waiting[SecureTokens.Hash(code)] = (grant, now + Lifetime);
        return code;
    }

    /// <summary>What the code stands for, once: a second try finds nothing.</summary>
    public ConnectorGrant? Take(string? code)
        => !string.IsNullOrEmpty(code) && _waiting.TryRemove(SecureTokens.Hash(code), out var held) && held.ExpiresAt > clock.UtcNow
            ? held.Grant
            : null;
}
