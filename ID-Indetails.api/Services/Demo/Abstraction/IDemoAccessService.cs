namespace ID_Indetails.api.Services.Demo.Abstraction;

/// <summary>The demo server's access code (docs/demo.md, "Access code"). Used only when Demo:Enabled is on.</summary>
public interface IDemoAccessService
{
    /// <summary>Whether the cookie's token is one the code in force signed and still lasts.</summary>
    bool HasAccess(string? token);

    /// <summary>
    /// The token for the cookie, when <paramref name="code"/> is right. Throws <c>UnauthenticatedException</c>
    /// (<c>demo_access_code_wrong</c>) otherwise.
    /// </summary>
    (string Token, DateTimeOffset ExpiresAt) Enter(string code);
}
