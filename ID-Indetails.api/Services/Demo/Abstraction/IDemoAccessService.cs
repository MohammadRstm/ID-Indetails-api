namespace ID_Indetails.api.Services.Demo.Abstraction;

/// <summary>The demo server's access code (docs/demo.md, "Access code"). Used only when Demo:Enabled is on.</summary>
public interface IDemoAccessService
{
    /// <summary>Whether the cookie's token is one the code in force signed and still lasts.</summary>
    Task<bool> HasAccessAsync(string? token, CancellationToken cancellationToken = default);

    /// <summary>
    /// The token for the cookie, when <paramref name="code"/> is right. A new code from "Forgot the code" replaces the old
    /// one the first time it is entered. Throws <c>UnauthenticatedException</c> (<c>demo_access_code_wrong</c>) otherwise.
    /// </summary>
    Task<(string Token, DateTimeOffset ExpiresAt)> EnterAsync(string code, CancellationToken cancellationToken = default);

    /// <summary>Emails a new code to the owner. The code in force keeps working until the new one is first used.</summary>
    Task SendNewCodeAsync(CancellationToken cancellationToken = default);
}

/// <summary>Sends a new access code to the owner, through the demo's one real SMTP account.</summary>
public interface IDemoAccessMailer
{
    Task SendAsync(string code, CancellationToken cancellationToken = default);
}
