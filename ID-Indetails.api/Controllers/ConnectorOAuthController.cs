using System.Text;
using ID_Indetails.api.Business.Connector;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.DTO.Response.Connector;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.RateLimiting;
using ID_Indetails.api.Services.Connector.Abstraction;
using ID_Indetails.api.Services.Connector.Implementation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// The addresses Claude's and ChatGPT's own servers use to connect a person (docs/connector.md, "Signing in"). Open to
/// anyone, as OAuth 2.1 has them: they give nothing without the app's secret and a person's yes on Hourline's own page.
/// Their paths, names and errors are the standard's, not this API's. Not found while the connector is off.
/// </summary>
[ApiController]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class ConnectorOAuthController(IConnectorSignInService signIn, IOptions<ConnectorOptions> options) : ControllerBase
{
    /// <summary>What the connector is and who signs people in to it.</summary>
    [HttpGet("/.well-known/oauth-protected-resource")]
    [HttpGet("/.well-known/oauth-protected-resource" + ConnectorOptions.Path)]
    public IActionResult Resource()
    {
        var connector = Connector();
        return Ok(new Dictionary<string, object>
        {
            ["resource"] = connector.Resource,
            ["resource_name"] = "Hourline",
            ["authorization_servers"] = new[] { connector.Issuer },
            ["scopes_supported"] = new[] { ConnectorScopes.Hourline },
            ["bearer_methods_supported"] = new[] { "header" },
        });
    }

    /// <summary>How an app signs a person in.</summary>
    [HttpGet("/.well-known/oauth-authorization-server")]
    public IActionResult Server()
    {
        var connector = Connector();
        return Ok(new Dictionary<string, object>
        {
            ["issuer"] = connector.Issuer,
            ["authorization_endpoint"] = connector.Issuer + "/oauth/authorize",
            ["token_endpoint"] = connector.Issuer + "/oauth/token",
            ["response_types_supported"] = new[] { "code" },
            ["grant_types_supported"] = new[] { "authorization_code", "refresh_token" },
            ["code_challenge_methods_supported"] = new[] { "S256" },
            ["token_endpoint_auth_methods_supported"] = new[] { "client_secret_post", "client_secret_basic" },
            ["scopes_supported"] = new[] { ConnectorScopes.Hourline, ConnectorScopes.Offline },
            ["authorization_response_iss_parameter_supported"] = true,
        });
    }

    /// <summary>Where an app sends a person's browser: on to Hourline's page, where they sign in and answer.</summary>
    [HttpGet("/oauth/authorize")]
    public IActionResult Authorize(
        [FromQuery(Name = "client_id")] string? clientId,
        [FromQuery(Name = "redirect_uri")] string? redirectUri,
        [FromQuery(Name = "response_type")] string? responseType,
        [FromQuery(Name = "code_challenge")] string? codeChallenge,
        [FromQuery(Name = "code_challenge_method")] string? codeChallengeMethod,
        [FromQuery] string? resource,
        [FromQuery] string? state)
    {
        Connector();
        return Redirect(signIn.PageFor(new ConnectorAuthorizeRequest(
            clientId, redirectUri, responseType, codeChallenge, codeChallengeMethod, resource, state)));
    }

    /// <summary>Swaps a code, or a renewal key, for new keys.</summary>
    [HttpPost("/oauth/token")]
    [Consumes("application/x-www-form-urlencoded")]
    [EnableRateLimiting(RateLimitPolicies.Refresh)]
    public async Task<IActionResult> Token(
        [FromForm(Name = "client_id")] string? clientId,
        [FromForm(Name = "client_secret")] string? clientSecret,
        [FromForm(Name = "grant_type")] string? grantType,
        [FromForm(Name = "code")] string? code,
        [FromForm(Name = "redirect_uri")] string? redirectUri,
        [FromForm(Name = "code_verifier")] string? codeVerifier,
        [FromForm(Name = "refresh_token")] string? refreshToken,
        CancellationToken cancellationToken)
    {
        Connector();
        if (BasicCredentials() is { } basic)
        {
            (clientId, clientSecret) = basic;
        }

        var result = await signIn.IssueKeysAsync(
            new ConnectorKeysRequest(clientId, clientSecret, grantType, code, redirectUri, codeVerifier, refreshToken), cancellationToken);
        return result.Keys is not null
            ? Ok(result.Keys)
            : StatusCode(
                result.Error == "invalid_client" ? StatusCodes.Status401Unauthorized : StatusCodes.Status400BadRequest,
                new ConnectorKeysError(result.Error!));
    }

    private ConnectorOptions Connector()
        => options.Value.Enabled ? options.Value : throw new NotFoundException("The connector is off.");

    /// <summary>The app's id and secret when it sends them as a Basic header, each percent-encoded (RFC 6749, 2.3.1).</summary>
    private (string Id, string Secret)? BasicCredentials()
    {
        const string scheme = "Basic ";
        var header = Request.Headers[HeaderNames.Authorization].ToString();
        if (!header.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(header[scheme.Length..].Trim())).Split(':', 2);
            return parts.Length == 2 ? (Uri.UnescapeDataString(parts[0]), Uri.UnescapeDataString(parts[1])) : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
