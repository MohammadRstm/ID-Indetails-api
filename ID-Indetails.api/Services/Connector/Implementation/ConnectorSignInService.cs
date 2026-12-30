using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Connector;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Connector;
using ID_Indetails.api.DTO.Response.Connector;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Auth.Abstraction;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Services.Auth.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Common.Implementation;
using ID_Indetails.api.Services.Connector.Abstraction;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Connector.Implementation;

public sealed class ConnectorSignInService(
    IOptions<ConnectorOptions> connectorOptions,
    IOptions<FrontendOptions> frontendOptions,
    ConnectorCodes codes,
    IConnectorKeys keys,
    IRefreshTokenRepository refreshTokens,
    IUserRepository users,
    IPermissionService permissions,
    IUnitOfWork unitOfWork,
    IClock clock,
    ILoggerFactory loggerFactory) : IConnectorSignInService
{
    private readonly ConnectorOptions _options = connectorOptions.Value;
    private readonly ILogger _security = loggerFactory.CreateLogger(SecurityLog.Category);

    public string PageFor(ConnectorAuthorizeRequest request)
    {
        var page = frontendOptions.Value.ConnectUrl;
        if (KnownApp(request) is null)
        {
            return QueryHelpers.AddQueryString(page, "problem", "unknown_app");
        }

        return ConnectorSignInRules.ProblemWith(request, _options.Resource) is { } problem
            ? BackToApp(request, "error", problem)
            : QueryHelpers.AddQueryString(page, new Dictionary<string, string?>
            {
                ["client_id"] = request.ClientId,
                ["redirect_uri"] = request.RedirectUri,
                ["response_type"] = request.ResponseType,
                ["code_challenge"] = request.CodeChallenge,
                ["code_challenge_method"] = request.CodeChallengeMethod,
                ["resource"] = request.Resource,
                ["state"] = request.State,
            });
    }

    public ConnectorAppResponse DescribeApp(string clientId)
        => new((_options.Find(clientId) ?? throw UnknownApp()).Name);

    public ConnectorAnswerResponse Answer(long userId, AllowConnectorAppRequest answer)
    {
        var request = new ConnectorAuthorizeRequest(
            answer.ClientId, answer.RedirectUri, answer.ResponseType, answer.CodeChallenge, answer.CodeChallengeMethod, answer.Resource, answer.State);
        var app = KnownApp(request) ?? throw UnknownApp();
        if (ConnectorSignInRules.ProblemWith(request, _options.Resource) is { } problem)
        {
            return new(BackToApp(request, "error", problem));
        }

        if (!answer.Allow)
        {
            return new(BackToApp(request, "error", "access_denied"));
        }

        _security.LogInformation("User {UserId} allowed {App} to connect.", userId, app.Name);
        return new(BackToApp(request, "code", codes.New(new ConnectorGrant(userId, app.Client, answer.RedirectUri, answer.CodeChallenge))));
    }

    public async Task<ConnectorKeysResult> IssueKeysAsync(ConnectorKeysRequest request, CancellationToken cancellationToken = default)
    {
        if (_options.Find(request.ClientId) is not { } app
            || !SecureTokens.FixedTimeEquals(request.ClientSecret ?? string.Empty, app.Options.ClientSecret))
        {
            _security.LogWarning("An app asked the connector for keys with a wrong id or secret.");
            return Refused("invalid_client");
        }

        return request.GrantType switch
        {
            "authorization_code" => await ConnectAsync(app, request, cancellationToken),
            "refresh_token" => await RenewAsync(app, request, cancellationToken),
            _ => Refused("unsupported_grant_type"),
        };
    }

    public async Task<IReadOnlyList<ConnectorConnectionResponse>> ListAsync(long userId, CancellationToken cancellationToken = default)
        => (await refreshTokens.ListConnectionsAsync(userId, ConnectorApps.Clients, clock.UtcNow, cancellationToken))
            .Select(c => new ConnectorConnectionResponse(c.SessionId, c.Client, ConnectorApps.NameOf(c.Client), c.StartedAt, c.LastUsedAt))
            .OrderByDescending(c => c.LastUsedAt)
            .ToList();

    public async Task EndAsync(long userId, Guid connectionId, CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var mine = await refreshTokens.ListConnectionsAsync(userId, ConnectorApps.Clients, now, cancellationToken);
        if (mine.All(c => c.SessionId != connectionId))
        {
            throw new NotFoundException("This connection has already ended.");
        }

        await refreshTokens.RevokeSessionAsync(connectionId, now, RevokeReason.SignedOut, cancellationToken);
        _security.LogInformation("User {UserId} ended connection {ConnectionId}.", userId, connectionId);
    }

    /// <summary>The first keys of a new connection, for the code its person's yes made.</summary>
    private async Task<ConnectorKeysResult> ConnectAsync(ConnectorApp app, ConnectorKeysRequest request, CancellationToken cancellationToken)
    {
        if (codes.Take(request.Code) is not { } grant
            || grant.App != app.Client
            || grant.RedirectUri != request.RedirectUri
            || !ConnectorSignInRules.Proves(request.CodeVerifier, grant.CodeChallenge)
            || !await MayConnectAsync(grant.UserId, cancellationToken))
        {
            return Refused("invalid_grant");
        }

        var connectionId = Guid.NewGuid();
        var renewal = StageRenewalKey(grant.UserId, connectionId, app);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Issued(grant.UserId, connectionId, app, renewal.Value);
    }

    private async Task<ConnectorKeysResult> RenewAsync(ConnectorApp app, ConnectorKeysRequest request, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        if (string.IsNullOrEmpty(request.RefreshToken)
            || await refreshTokens.GetByHashAsync(SecureTokens.Hash(request.RefreshToken), cancellationToken) is not { SessionId: { } connectionId } used
            || used.Client != app.Client)
        {
            return Refused("invalid_grant");
        }

        var renewal = ConnectorSignInRules.Renew(
            used.ExpiresAt, used.RevokedAt, used.RevokeReason, now, TimeSpan.FromSeconds(_options.ReplayGraceSeconds));
        if (renewal == ConnectorRenewal.ConnectionEnded)
        {
            _security.LogWarning(
                "Renewal key {TokenId} of user {UserId} came back long after its use; ending that connection.", used.Id, used.UserId);
            await refreshTokens.RevokeSessionAsync(connectionId, now, RevokeReason.Revoked, cancellationToken);
        }

        if (renewal != ConnectorRenewal.Renewed || !await MayConnectAsync(used.UserId, cancellationToken))
        {
            return Refused("invalid_grant");
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var rotated = await refreshTokens.TryRevokeAsync(used.Id, now, RevokeReason.Rotated, cancellationToken);
        var next = StageRenewalKey(used.UserId, connectionId, app);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (rotated)
        {
            await refreshTokens.SetReplacedByAsync(used.Id, next.Stored.Id, cancellationToken);
        }

        // A key used a moment ago still renews, but a connection the person ended stays ended. Read once the new key is
        // stored: an ending before that shows here, and one after it ends the new key too.
        if (await refreshTokens.WasSessionEndedAsync(connectionId, cancellationToken))
        {
            return Refused("invalid_grant");
        }

        await transaction.CommitAsync(cancellationToken);
        return Issued(used.UserId, connectionId, app, next.Value);
    }

    /// <summary>Whether the person may still use the connector: read again at every key, as on every call.</summary>
    private async Task<bool> MayConnectAsync(long userId, CancellationToken cancellationToken)
        => await users.GetByIdAsync(userId, cancellationToken) is { Status: UserStatus.Active, SessionsRevokedAt: null, MustChangePassword: false }
            && (await permissions.GetAccessAsync(userId, cancellationToken)).Has(PermissionCodes.ConnectorUse);

    private (string Value, RefreshToken Stored) StageRenewalKey(long userId, Guid connectionId, ConnectorApp app)
    {
        var now = clock.UtcNow;
        var (value, hash) = SecureTokens.NewRefreshToken();
        var stored = new RefreshToken
        {
            UserId = userId,
            TokenHash = hash,
            CreatedAt = now,
            ExpiresAt = now.AddDays(_options.RenewalKeyDays),
            Client = app.Client,
            SessionId = connectionId,
        };
        refreshTokens.Add(stored);
        return (value, stored);
    }

    private ConnectorKeysResult Issued(long userId, Guid connectionId, ConnectorApp app, string renewalKey)
    {
        var (key, expiresAt) = keys.NewAccessKey(userId, connectionId, app.Client);
        return new(
            new ConnectorKeysResponse(key, "Bearer", (int)(expiresAt - clock.UtcNow).TotalSeconds, renewalKey, ConnectorScopes.Hourline),
            null);
    }

    private static ConnectorKeysResult Refused(string error) => new(null, error);

    private ConnectorApp? KnownApp(ConnectorAuthorizeRequest request)
        => _options.Find(request.ClientId) is { } app && ConnectorSignInRules.IsReturnAddress(app.Options.ReturnAddresses, request.RedirectUri) ? app : null;

    /// <summary>The app's own address with the answer, what it sent to recognise it by, and who answered.</summary>
    private string BackToApp(ConnectorAuthorizeRequest request, string name, string value)
    {
        var answer = new Dictionary<string, string?> { [name] = value, ["iss"] = _options.Issuer };
        if (!string.IsNullOrEmpty(request.State))
        {
            answer["state"] = request.State;
        }

        return QueryHelpers.AddQueryString(request.RedirectUri!, answer);
    }

    private static NotFoundException UnknownApp() => new("This app isn't set up to connect to Hourline.");
}

public static class ConnectorScopes
{
    /// <summary>The one thing an app may ask for: to act as the person, who can see and do only what Hourline lets them.</summary>
    public const string Hourline = "hourline";

    /// <summary>What an app that keeps a connection asks for besides: a renewal key, which it gets either way.</summary>
    public const string Offline = "offline_access";
}
