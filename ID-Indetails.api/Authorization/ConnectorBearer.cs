using System.Security.Claims;
using System.Text;
using ID_Indetails.api.Business.Auth;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Repositories.Auth.Abstraction;
using ID_Indetails.api.Services.Auth.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ID_Indetails.api.Authorization;

/// <summary>
/// How a call from Claude or ChatGPT is signed in (docs/connector.md): the connector's own key, which nothing else
/// accepts, checked against the person and their connection on every call. A key that no longer stands reads as signed
/// out, so the app asks the person to sign in again.
/// </summary>
public static class ConnectorBearer
{
    public static void Configure(JwtBearerOptions options, JwtOptions jwt, ConnectorOptions connector)
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = connector.Issuer,
            ValidateAudience = true,
            ValidAudience = connector.Resource,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = AuthClaimTypes.UserId,
            AuthenticationType = AuthorizationPolicies.ConnectorScheme,
        };
        options.Events = new JwtBearerEvents { OnTokenValidated = SignInAsync };
    }

    /// <summary>What a refused call is told: where the app finds how to sign the person in.</summary>
    public static string Challenge(ConnectorOptions connector, bool keyRefused)
        => $"Bearer {(keyRefused ? "error=\"invalid_token\", " : string.Empty)}"
            + $"resource_metadata=\"{connector.Issuer}/.well-known/oauth-protected-resource{ConnectorOptions.Path}\", "
            + "scope=\"hourline\"";

    private static async Task SignInAsync(TokenValidatedContext context)
    {
        var services = context.HttpContext.RequestServices;
        var cancellationToken = context.HttpContext.RequestAborted;
        if (!long.TryParse(context.Principal?.FindFirst(AuthClaimTypes.UserId)?.Value, out var userId)
            || !Guid.TryParse(context.Principal?.FindFirst(AuthClaimTypes.ConnectionId)?.Value, out var connectionId)
            || context.Principal?.FindFirst(AuthClaimTypes.ConnectorApp) is not { } app
            || context.SecurityToken is not JsonWebToken key)
        {
            context.Fail("The key names no connection.");
            return;
        }

        var access = await services.GetRequiredService<IPermissionService>().GetAccessAsync(userId, cancellationToken);
        if (!SessionRules.Accepts(key.IssuedAt, access.SessionsRevokedAt, access.SessionsValidFrom)
            || !access.Has(PermissionCodes.ConnectorUse)
            || !await services.GetRequiredService<IRefreshTokenRepository>()
                .IsSessionLiveAsync(userId, connectionId, services.GetRequiredService<IClock>().UtcNow, cancellationToken)
            || await services.GetRequiredService<IUserRepository>().GetByIdAsync(userId, cancellationToken)
                is not { Status: UserStatus.Active, MustChangePassword: false } user)
        {
            context.Fail("The connection was ended.");
            return;
        }

        // the person exactly as their own sign-in shows them, and the connection the call came through
        var principal = StaffPrincipal.For(user);
        ((ClaimsIdentity)principal.Identity!).AddClaims([new(AuthClaimTypes.ConnectionId, connectionId.ToString()), new(app.Type, app.Value)]);
        context.Principal = principal;
    }
}
