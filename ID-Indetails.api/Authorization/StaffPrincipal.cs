using System.Security.Claims;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Models;

namespace ID_Indetails.api.Authorization;

/// <summary>
/// A staff member as a signed-in request shows them, for work the server does for them in the background with no
/// request of theirs (a "Plan with Proton" run). The principal carries the same claims as their access token
/// (<c>Services/Auth/Implementation/AccessTokenService.cs</c>), never more. Permissions are not in it: every check
/// reads them from the database by user id, so a permission taken away applies at the next check.
/// </summary>
public static class StaffPrincipal
{
    /// <summary>Marks the identity as made by the server, not read from a token.</summary>
    public const string AuthenticationType = "background";

    public static ClaimsPrincipal For(User user)
    {
        var claims = new List<Claim>
        {
            new(AuthClaimTypes.UserId, user.Id.ToString()),
            new(AuthClaimTypes.Email, user.Email),
            new(AuthClaimTypes.FirstName, user.FirstName ?? string.Empty),
            new(AuthClaimTypes.LastName, user.LastName ?? string.Empty),
            new(AuthClaimTypes.Role, user.RoleCode),
            new(AuthClaimTypes.MustChangePassword, user.MustChangePassword ? "true" : "false"),
        };
        if (user.DomainCode is not null) claims.Add(new Claim(AuthClaimTypes.Domain, user.DomainCode));
        if (user.Team is not null) claims.Add(new Claim(AuthClaimTypes.Team, user.Team.Name));
        if (!string.IsNullOrEmpty(user.Position)) claims.Add(new Claim(AuthClaimTypes.Position, user.Position));

        return new ClaimsPrincipal(new ClaimsIdentity(claims, AuthenticationType, AuthClaimTypes.UserId, AuthClaimTypes.Role));
    }

    /// <summary>
    /// Until disposed, the services of <paramref name="services"/> see <paramref name="principal"/> as the signed-in
    /// person (<see cref="ICurrentUser"/> reads it from the request), on this asynchronous flow only.
    /// </summary>
    public static IDisposable ActAs(IHttpContextAccessor accessor, ClaimsPrincipal principal, IServiceProvider services)
    {
        accessor.HttpContext = new DefaultHttpContext { User = principal, RequestServices = services };
        return new Leave(accessor);
    }

    private sealed class Leave(IHttpContextAccessor accessor) : IDisposable
    {
        public void Dispose() => accessor.HttpContext = null;
    }
}
