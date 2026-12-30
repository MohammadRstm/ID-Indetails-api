using System.Security.Cryptography;
using System.Text;
using ID_Indetails.api.Business.Connector;
using ID_Indetails.api.Enums;
using Microsoft.AspNetCore.WebUtilities;

namespace ID_Indetails.UnitTests.Business;

public sealed class ConnectorSignInRulesTests
{
    private const string Resource = "https://connect.example.com/mcp";

    private static readonly DateTime Now = new(2026, 12, 30, 10, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Grace = TimeSpan.FromMinutes(5);

    private static readonly string Challenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes("the-verifier")));

    private static ConnectorAuthorizeRequest Request() => new("hourline-claude", "https://claude.ai/api/mcp/auth_callback", "code", Challenge, "S256", Resource, "state");

    [Theory]
    [InlineData("https://claude.ai/api/mcp/auth_callback", true)]
    [InlineData("https://claude.ai/api/mcp/auth_callback/", false)]
    [InlineData("https://claude.ai/api/mcp/auth_callback?next=evil", false)]
    [InlineData("http://claude.ai/api/mcp/auth_callback", false)]
    [InlineData("https://claude.ai.evil.com/api/mcp/auth_callback", false)]
    [InlineData("https://chatgpt.com/connector/oauth/AbC-12_x", true)]
    [InlineData("https://chatgpt.com/connector/oauth/", false)]
    [InlineData("https://chatgpt.com/connector/oauth/a/b", false)]
    [InlineData("https://chatgpt.com/connector/oauth/..%2Fevil", false)]
    [InlineData("https://chatgpt.com/connector/oauth/a?next=evil", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_the_apps_own_addresses_get_an_answer(string? address, bool own)
    {
        string[] allowed = ["https://claude.ai/api/mcp/auth_callback", "https://chatgpt.com/connector/oauth/"];

        Assert.Equal(own, ConnectorSignInRules.IsReturnAddress(allowed, address));
    }

    [Fact]
    public void A_request_must_ask_for_a_code_with_a_hashed_proof_and_for_this_server()
    {
        Assert.Null(ConnectorSignInRules.ProblemWith(Request(), Resource));
        Assert.Null(ConnectorSignInRules.ProblemWith(Request() with { Resource = Resource + "/" }, Resource));
        Assert.Null(ConnectorSignInRules.ProblemWith(Request() with { Resource = null }, Resource));

        Assert.Equal("unsupported_response_type", ConnectorSignInRules.ProblemWith(Request() with { ResponseType = "token" }, Resource));
        Assert.Equal("invalid_request", ConnectorSignInRules.ProblemWith(Request() with { CodeChallengeMethod = "plain" }, Resource));
        Assert.Equal("invalid_request", ConnectorSignInRules.ProblemWith(Request() with { CodeChallenge = null }, Resource));
        Assert.Equal("invalid_request", ConnectorSignInRules.ProblemWith(Request() with { CodeChallenge = "short" }, Resource));
        Assert.Equal("invalid_target", ConnectorSignInRules.ProblemWith(Request() with { Resource = "https://other.example.com/mcp" }, Resource));
    }

    [Fact]
    public void Only_the_app_that_asked_can_use_the_code()
    {
        Assert.True(ConnectorSignInRules.Proves("the-verifier", Challenge));
        Assert.False(ConnectorSignInRules.Proves("another-verifier", Challenge));
        Assert.False(ConnectorSignInRules.Proves(Challenge, Challenge));
        Assert.False(ConnectorSignInRules.Proves(null, Challenge));
    }

    [Fact]
    public void A_renewal_key_works_once_and_for_a_moment_after_and_ends_the_connection_when_it_comes_back_later()
    {
        ConnectorRenewal Renew(DateTime? revokedAt, RevokeReason? reason, DateTime? expiresAt = null)
            => ConnectorSignInRules.Renew(expiresAt ?? Now.AddDays(1), revokedAt, reason, Now, Grace);

        Assert.Equal(ConnectorRenewal.Renewed, Renew(null, null));
        Assert.Equal(ConnectorRenewal.Refused, Renew(null, null, expiresAt: Now));
        Assert.Equal(ConnectorRenewal.Renewed, Renew(Now - Grace, RevokeReason.Rotated));
        Assert.Equal(ConnectorRenewal.ConnectionEnded, Renew(Now - Grace - TimeSpan.FromSeconds(1), RevokeReason.Rotated));
        Assert.Equal(ConnectorRenewal.Refused, Renew(Now, RevokeReason.SignedOut));
        Assert.Equal(ConnectorRenewal.Refused, Renew(Now, RevokeReason.Revoked));
    }
}
