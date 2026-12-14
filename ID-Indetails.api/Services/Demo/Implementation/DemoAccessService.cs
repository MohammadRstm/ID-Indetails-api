using ID_Indetails.api.Business.Demo;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Demo.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Demo.Implementation;

/// <summary>
/// The code is Demo:AccessCode, from the server's .env. To change it, edit the .env and deploy: every browser that entered
/// the old one then has to enter the new one.
/// </summary>
public sealed class DemoAccessService(IOptions<DemoOptions> options, IOptions<JwtOptions> jwt, IClock clock) : IDemoAccessService
{
    private string CodeHash => DemoAccessRules.Hash(options.Value.AccessCode);

    private DateTimeOffset Now => new(clock.UtcNow, TimeSpan.Zero);

    public bool HasAccess(string? token) => DemoAccessRules.ValidToken(token, Now, CodeHash, jwt.Value.SigningKey);

    public (string Token, DateTimeOffset ExpiresAt) Enter(string code)
    {
        if (!DemoAccessRules.Matches(code, CodeHash))
        {
            throw new UnauthenticatedException(ErrorCodes.DemoAccessCodeWrong, "That isn't the access code.");
        }

        var expiresAt = Now.AddDays(options.Value.AccessDays);
        return (DemoAccessRules.Token(expiresAt, CodeHash, jwt.Value.SigningKey), expiresAt);
    }
}
