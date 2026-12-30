using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.Auth.Abstraction;

/// <summary>One sign-in that is still live. <paramref name="LastUsedAt"/> is when it last got a new token.</summary>
public sealed record ClientSession(Guid SessionId, RefreshTokenClient Client, DateTime StartedAt, DateTime LastUsedAt);

public interface IRefreshTokenRepository
{
    /// <summary>Untracked, with the user and their team loaded.</summary>
    Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    /// <summary>
    /// The tokens after <paramref name="token"/> along <c>replaced_by_id</c>, in order, walking past superseded ones and
    /// stopping at the first that isn't superseded (included). Untracked.
    /// </summary>
    Task<IReadOnlyList<RefreshToken>> SuccessorsAsync(RefreshToken token, CancellationToken cancellationToken = default);

    /// <summary>Stages a new token; saved by the unit of work.</summary>
    void Add(RefreshToken token);

    /// <summary>
    /// Revokes the token only if it is still active, in a single statement. Returns false when
    /// another request already used it, which is how concurrent reuse is detected.
    /// </summary>
    Task<bool> TryRevokeAsync(long tokenId, DateTime revokedAt, RevokeReason reason, CancellationToken cancellationToken = default);

    Task SetReplacedByAsync(long tokenId, long replacedById, CancellationToken cancellationToken = default);

    /// <summary>Signs the user out everywhere: every active token becomes <see cref="RevokeReason.Revoked"/>.</summary>
    Task RevokeAllActiveForUserAsync(long userId, DateTime revokedAt, CancellationToken cancellationToken = default);

    /// <summary>Whether the person's session still has a valid refresh token.</summary>
    Task<bool> IsSessionLiveAsync(long userId, Guid sessionId, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>Whether the session was ended, by its person or for them, whatever tokens it holds since.</summary>
    Task<bool> WasSessionEndedAsync(Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>The person's live sessions of these kinds: an app connected through the connector (docs/connector.md) is one.</summary>
    Task<IReadOnlyList<ClientSession>> ListConnectionsAsync(
        long userId, IReadOnlyList<RefreshTokenClient> clients, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>Ends one session: its active tokens stop working.</summary>
    Task RevokeSessionAsync(Guid sessionId, DateTime revokedAt, RevokeReason reason, CancellationToken cancellationToken = default);
}
