using System.Globalization;
using System.Text;
using System.Threading.RateLimiting;
using ID_Indetails.api.Authorization;
using ID_Indetails.api.Authorization.Handlers;
using ID_Indetails.api.Business.Auth;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Hubs;
using ID_Indetails.api.Middlewares;
using ID_Indetails.api.RateLimiting;
using ID_Indetails.api.Repositories.Portal.Abstraction;
using ID_Indetails.api.Services.Auth.Abstraction;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ID_Indetails.api.Extensions;

public static class AuthServiceCollectionExtensions
{
    /// <summary>JWT authentication, permission-based authorization, the refresh cookie and rate limits.</summary>
    public static IServiceCollection AddAuth(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtOptions>().BindConfiguration(JwtOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RefreshTokenOptions>().BindConfiguration(RefreshTokenOptions.SectionName)
            .ValidateDataAnnotations()
            .Validate(o => Enum.TryParse<SameSiteMode>(o.SameSite, true, out _), "RefreshToken:SameSite must be Strict, Lax or None.")
            .ValidateOnStart();
        services.AddOptions<MobileSessionOptions>().BindConfiguration(MobileSessionOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<SetupOptions>().BindConfiguration(SetupOptions.SectionName);
        services.AddOptions<RateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();

        services.AddOptions<PortalOptions>().BindConfiguration(PortalOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();

        services.AddOptions<ConnectorOptions>().BindConfiguration(ConnectorOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        var connector = configuration.GetSection(ConnectorOptions.SectionName).Get<ConnectorOptions>() ?? new ConnectorOptions();
        var jwt = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
        var portal = configuration.GetSection(PortalOptions.SectionName).Get<PortalOptions>() ?? new PortalOptions();

        services
            .AddAuthentication(AuthorizationPolicies.ByPathScheme)
            // A request is signed in the way its path expects: the portal's with the client's token, the connector's with
            // its own key, everything else with the staff token. So a client's request is checked once, and the rate limit sees the client.
            .AddPolicyScheme(AuthorizationPolicies.ByPathScheme, null, options => options.ForwardDefaultSelector = context =>
                IsPortalPath(context.Request.Path) ? AuthorizationPolicies.PortalScheme
                    : context.Request.Path.StartsWithSegments(ConnectorOptions.Path) ? AuthorizationPolicies.ConnectorScheme
                    : JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(AuthorizationPolicies.ConnectorScheme, options => ConnectorBearer.Configure(options, jwt, connector))
            .AddJwtBearer(options =>
            {
                // Keep claim names exactly as issued ("sub", "role", ...).
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(1),
                    NameClaimType = AuthClaimTypes.UserId,
                    RoleClaimType = AuthClaimTypes.Role,
                };

                // WebSockets can't send headers, so the live connection alone may pass the token in the query string.
                // Request logging stays at Warning, so query strings aren't logged.
                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        if (context.Request.Path.StartsWithSegments(LiveHub.Path)
                            && context.Request.Query["access_token"] is { Count: > 0 } token)
                        {
                            context.Token = token;
                        }

                        return Task.CompletedTask;
                    },

                    // Sessions a super admin ended stay ended (SessionRules), read from the per-user access cache.
                    OnTokenValidated = async context =>
                    {
                        if (!long.TryParse(context.Principal?.FindFirst(AuthClaimTypes.UserId)?.Value, out var userId)
                            || context.SecurityToken is not JsonWebToken token)
                        {
                            context.Fail("The token has no user.");
                            return;
                        }

                        var access = await context.HttpContext.RequestServices.GetRequiredService<IPermissionService>()
                            .GetAccessAsync(userId, context.HttpContext.RequestAborted);
                        if (!SessionRules.Accepts(token.IssuedAt, access.SessionsRevokedAt, access.SessionsValidFrom))
                        {
                            context.Fail("The session was ended.");
                        }
                    },
                };
            })
            // The client portal: the same issuer and key, its own audience and its own id claim, so a client's token is
            // refused by every staff endpoint and a staff token by every portal endpoint (docs/client-portal.md).
            .AddJwtBearer(AuthorizationPolicies.PortalScheme, options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = portal.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(1),
                    NameClaimType = AuthClaimTypes.PortalAccountId,
                    AuthenticationType = AuthorizationPolicies.PortalScheme,
                };
                options.Events = new JwtBearerEvents
                {
                    // the portal's live connection passes its token in the query string, like the staff one
                    OnMessageReceived = context =>
                    {
                        if (context.Request.Path.StartsWithSegments(PortalHub.Path)
                            && context.Request.Query["access_token"] is { Count: > 0 } token)
                        {
                            context.Token = token;
                        }

                        return Task.CompletedTask;
                    },

                    // An account that is no longer active, or whose sessions were ended, is refused at once.
                    OnTokenValidated = async context =>
                    {
                        if (!long.TryParse(context.Principal?.FindFirst(AuthClaimTypes.PortalAccountId)?.Value, out var accountId)
                            || context.Principal?.FindFirst(AuthClaimTypes.UserId) is not null
                            || context.SecurityToken is not JsonWebToken token)
                        {
                            context.Fail("The token has no portal account.");
                            return;
                        }

                        var account = await context.HttpContext.RequestServices.GetRequiredService<IPortalAccountRepository>()
                            .GetSessionStateAsync(accountId, context.HttpContext.RequestAborted);
                        if (account is not { Status: PortalAccountStatus.Active }
                            || !SessionRules.Accepts(token.IssuedAt, null, account.SessionsValidFrom))
                        {
                            context.Fail("The session was ended.");
                        }
                    },
                };
            });

        services.AddAuthorization(options =>
        {
            options.DefaultPolicy = AuthorizationPolicies.Default;
            // An endpoint with no authorization attribute still requires a signed-in user, so a forgotten
            // attribute fails closed. Public endpoints opt out with [AllowAnonymous].
            options.FallbackPolicy = AuthorizationPolicies.Default;
            options.AddPolicy(AuthorizationPolicies.AllowPendingPasswordChange, p => p.RequireAuthenticatedUser());
            options.AddPolicy(AuthorizationPolicies.Portal, p => p
                .AddAuthenticationSchemes(AuthorizationPolicies.PortalScheme)
                .RequireAuthenticatedUser()
                .RequireClaim(AuthClaimTypes.PortalAccountId));
            options.AddPolicy(AuthorizationPolicies.Connector, p => p
                .AddAuthenticationSchemes(AuthorizationPolicies.ConnectorScheme)
                .RequireAuthenticatedUser()
                .RequireClaim(AuthClaimTypes.ConnectionId));
        });
        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        services.AddScoped<IAuthorizationHandler, PermissionHandler>();
        services.AddSingleton<IAuthorizationHandler, PasswordChangeCompletedHandler>();
        services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationMiddlewareResultHandler, ApiAuthorizationResultHandler>();

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddSingleton<RefreshTokenCookie>();
        services.AddSingleton<PortalRefreshCookie>();
        services.AddScoped<ICurrentPortalAccount, CurrentPortalAccount>();

        var limits = configuration.GetSection(RateLimitOptions.SectionName).Get<RateLimitOptions>() ?? new RateLimitOptions();
        services.AddRateLimiter(options =>
        {
            // Applies to every endpoint, so new endpoints are covered without an attribute.
            // Runs after authentication (see Program.cs), so signed-in users get their own bucket.
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                // The public website's visitors load every picture through the API: their own, roomier bucket.
                if (context.Request.Path.StartsWithSegments(PublicWebsitePaths.Prefix))
                {
                    return RateLimitPartition.GetFixedWindowLimiter(
                        "website:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                        _ => PerMinute(limits.PublicWebsitePermitsPerMinute));
                }

                var userId = context.User.FindFirst(AuthClaimTypes.UserId)?.Value;
                // what Claude or ChatGPT asks for someone never uses up their own requests in the app
                if (userId is not null && context.Request.Path.StartsWithSegments(ConnectorOptions.Path))
                {
                    return RateLimitPartition.GetFixedWindowLimiter("connector:" + userId, _ => PerMinute(limits.ConnectorPermitsPerMinute));
                }

                // a client signed in to the portal has their own bucket, as a member of staff does: not their office's address
                var accountId = context.User.FindFirst(AuthClaimTypes.PortalAccountId)?.Value;
                return userId is not null
                    ? RateLimitPartition.GetFixedWindowLimiter("user:" + userId, _ => PerMinute(limits.UserPermitsPerMinute))
                    : accountId is not null
                    ? RateLimitPartition.GetFixedWindowLimiter("portal:" + accountId, _ => PerMinute(limits.UserPermitsPerMinute))
                    : RateLimitPartition.GetFixedWindowLimiter(
                        "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                        _ => PerMinute(limits.AnonymousPermitsPerMinute));
            });

            options.AddPolicy(RateLimitPolicies.Auth, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.AuthPermitsPerMinute, Window = TimeSpan.FromMinutes(1) }));

            options.AddPolicy(RateLimitPolicies.Refresh, context => RateLimitPartition.GetFixedWindowLimiter(
                "refresh:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                _ => PerMinute(limits.RefreshPermitsPerMinute)));

            options.AddPolicy(RateLimitPolicies.Credential, context => RateLimitPartition.GetFixedWindowLimiter(
                "credential:" + (context.User.FindFirst(AuthClaimTypes.UserId)?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                _ => PerMinute(limits.AuthPermitsPerMinute)));

            options.AddPolicy(RateLimitPolicies.Email, context => RateLimitPartition.GetFixedWindowLimiter(
                "email:" + (context.User.FindFirst(AuthClaimTypes.UserId)?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                _ => PerMinute(limits.EmailPermitsPerMinute)));

            options.AddPolicy(RateLimitPolicies.Export, context => RateLimitPartition.GetFixedWindowLimiter(
                "export:" + (context.User.FindFirst(AuthClaimTypes.UserId)?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                _ => PerMinute(limits.ExportPermitsPerMinute)));

            options.AddPolicy(RateLimitPolicies.Preview, context => RateLimitPartition.GetFixedWindowLimiter(
                "preview:" + (context.User.FindFirst(AuthClaimTypes.UserId)?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                _ => PerMinute(limits.PreviewPermitsPerMinute)));

            options.AddPolicy(RateLimitPolicies.Upload, context => RateLimitPartition.GetFixedWindowLimiter(
                "upload:" + (context.User.FindFirst(AuthClaimTypes.UserId)?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                _ => PerMinute(limits.UploadPermitsPerMinute)));

            // a client's portal token is read unchecked, as for PortalWrite below: only to pick their own bucket
            options.AddPolicy(RateLimitPolicies.BugReport, context => RateLimitPartition.GetFixedWindowLimiter(
                "bug-report:" + (context.User.FindFirst(AuthClaimTypes.UserId)?.Value
                    ?? (PortalAccountOf(context) is { } account ? $"portal:{account}@{context.Connection.RemoteIpAddress}" : null)
                    ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.BugReportPermitsPerHour, Window = TimeSpan.FromHours(1) }));

            options.AddPolicy(RateLimitPolicies.Proton, context => RateLimitPartition.GetFixedWindowLimiter(
                "proton:" + (context.User.FindFirst(AuthClaimTypes.UserId)?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                _ => PerMinute(limits.ProtonPermitsPerMinute)));

            // The portal token isn't the default scheme, so it is read here unchecked, only to pick the bucket; the
            // endpoint checks it. The bucket is the account at an address: a made-up token naming someone else's
            // account fills its own bucket, never theirs.
            options.AddPolicy(RateLimitPolicies.PortalWrite, context => RateLimitPartition.GetFixedWindowLimiter(
                $"portal-write:{PortalAccountOf(context) ?? "anonymous"}@{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}",
                _ => PerMinute(limits.PortalWritePermitsPerMinute)));

            options.AddPolicy(RateLimitPolicies.WebsiteContact, context => RateLimitPartition.GetFixedWindowLimiter(
                "website-contact:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.WebsiteContactPermitsPerHour, Window = TimeSpan.FromHours(1) }));

            options.AddPolicy(RateLimitPolicies.CareersApplication, context => RateLimitPartition.GetFixedWindowLimiter(
                "careers-application:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.CareersApplicationPermitsPerHour, Window = TimeSpan.FromHours(1) }));

            options.AddPolicy(RateLimitPolicies.WebsiteAnalytics, context => RateLimitPartition.GetFixedWindowLimiter(
                "website-analytics:" + (context.User.FindFirst(AuthClaimTypes.UserId)?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                _ => PerMinute(limits.WebsiteAnalyticsPermitsPerMinute)));

            options.AddPolicy(RateLimitPolicies.Setup, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.SetupPermitsPerHour, Window = TimeSpan.FromHours(1) }));

            options.AddPolicy(RateLimitPolicies.Demo, context => RateLimitPartition.GetFixedWindowLimiter(
                "demo:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.DemoPermitsPerHour, Window = TimeSpan.FromHours(1) }));

            options.OnRejected = (context, cancellationToken) =>
            {
                var http = context.HttpContext;
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    http.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                }

                http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(SecurityLog.Category).LogWarning(
                    "Rate limit reached on {Method} {Path} by {Caller}.",
                    http.Request.Method, SecurityLog.OneLine(http.Request.Path.Value), SecurityLog.Caller(http));
                return new ValueTask(ApiErrorWriter.WriteAsync(
                    http,
                    ErrorType.RateLimited,
                    ErrorCodes.TooManyRequests,
                    "Too many requests. Please wait a minute and try again.",
                    cancellationToken: cancellationToken));
            };
        });

        return services;
    }

    /// <summary>The client portal's endpoints and live connection: every one of them is for clients, or for anyone.</summary>
    private static bool IsPortalPath(PathString path)
        => path.StartsWithSegments(PortalPathPrefix) || path.StartsWithSegments(PortalHub.Path);

    private const string PortalPathPrefix = "/api/portal";

    private static FixedWindowRateLimiterOptions PerMinute(int permits)
        => new() { PermitLimit = permits, Window = TimeSpan.FromMinutes(1) };

    /// <summary>The portal account a bearer token names, read without checking it: only to choose a rate limit bucket.</summary>
    private static string? PortalAccountOf(HttpContext context)
    {
        var header = context.Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            var token = new JsonWebTokenHandler().ReadJsonWebToken(header["Bearer ".Length..].Trim());
            return token.TryGetClaim(AuthClaimTypes.PortalAccountId, out var claim) ? "account:" + claim.Value : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
