using ID_Indetails.api.Business.Demo;

namespace ID_Indetails.api.Authorization;

/// <summary>
/// The demo server's access cookie: HttpOnly, Secure, SameSite=Strict, on the whole site (Mailpit's /mail is behind it too).
/// </summary>
public static class DemoAccessCookie
{
    public static string? Read(HttpRequest request) => request.Cookies[DemoAccessRules.CookieName];

    public static void Write(HttpResponse response, string token, DateTimeOffset expiresAt)
        => response.Cookies.Append(DemoAccessRules.CookieName, token, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            Expires = expiresAt,
            IsEssential = true,
        });
}
