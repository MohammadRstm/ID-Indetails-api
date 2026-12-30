using System.Security.Cryptography;
using System.Text;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Connector.Abstraction;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ID_Indetails.api.Services.Connector.Implementation;

/// <summary>
/// Signs with the same key as staff tokens, but under the connector's own issuer and audience, so neither kind of key
/// opens what the other does.
/// </summary>
public sealed class ConnectorKeys(IOptions<JwtOptions> jwtOptions, IOptions<ConnectorOptions> connectorOptions, IClock clock) : IConnectorKeys
{
    private readonly JsonWebTokenHandler _handler = new();

    public (string Key, DateTime ExpiresAt) NewAccessKey(long userId, Guid connectionId, RefreshTokenClient app)
    {
        var now = clock.UtcNow;
        var expiresAt = now.AddMinutes(jwtOptions.Value.AccessTokenMinutes);
        var key = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = connectorOptions.Value.Issuer,
            Audience = connectorOptions.Value.Resource,
            IssuedAt = now,
            NotBefore = now,
            Expires = expiresAt,
            Claims = new Dictionary<string, object>
            {
                [AuthClaimTypes.UserId] = userId.ToString(),
                [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString("N"),
                [AuthClaimTypes.ConnectionId] = connectionId.ToString(),
                [AuthClaimTypes.ConnectorApp] = ConnectorApps.CodeOf(app),
            },
            SigningCredentials = new SigningCredentials(SigningKey(), SecurityAlgorithms.HmacSha256),
        });

        return (key, expiresAt);
    }

    public string ConfirmCode(Guid actionId, long userId, Guid connectionId)
        => WebEncoders.Base64UrlEncode(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(jwtOptions.Value.SigningKey),
            Encoding.UTF8.GetBytes($"connector-confirm:v1:{actionId:N}:{userId}:{connectionId:N}")));

    private SymmetricSecurityKey SigningKey() => new(Encoding.UTF8.GetBytes(jwtOptions.Value.SigningKey));
}
