using System.Security.Cryptography;
using System.Text;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Services.Common.Implementation;
using Microsoft.AspNetCore.WebUtilities;

namespace ID_Indetails.api.Business.Connector;

/// <summary>What Claude or ChatGPT asked for when it sent a person here to sign in (OAuth 2.1 with PKCE).</summary>
public sealed record ConnectorAuthorizeRequest(
    string? ClientId,
    string? RedirectUri,
    string? ResponseType,
    string? CodeChallenge,
    string? CodeChallengeMethod,
    string? Resource,
    string? State);

/// <summary>What a renewal key presented by an app leads to.</summary>
public enum ConnectorRenewal
{
    /// <summary>Unknown, lapsed or ended: refused, nothing else changes.</summary>
    Refused,

    /// <summary>Good: replaced by a new one. Also a key used moments ago, when an app asks twice at once or lost the answer.</summary>
    Renewed,

    /// <summary>A key used long ago came back: someone else may hold it, so this connection ends.</summary>
    ConnectionEnded,
}

/// <summary>The connector's sign-in rules (docs/connector.md, "Signing in").</summary>
public static class ConnectorSignInRules
{
    /// <summary>A SHA-256 hash in base64url, without padding.</summary>
    private const int ChallengeLength = 43;

    /// <summary>Whether <paramref name="address"/> is one of the app's own: exactly, or one part after an address ending in "/".</summary>
    public static bool IsReturnAddress(IEnumerable<string> allowed, string? address)
        => !string.IsNullOrEmpty(address) && allowed.Any(a => a.EndsWith('/')
            ? address.Length > a.Length && address.StartsWith(a, StringComparison.Ordinal)
                && address[a.Length..].All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
            : address == a);

    /// <summary>The OAuth error a request from a known app at its own address gets; null when it is in order.</summary>
    /// <param name="resource">The connector's own address: a key is never made for any other.</param>
    public static string? ProblemWith(ConnectorAuthorizeRequest request, string resource)
        => request.ResponseType != "code" ? "unsupported_response_type"
            : request.CodeChallengeMethod != "S256" || request.CodeChallenge?.Length != ChallengeLength ? "invalid_request"
            : request.Resource is { Length: > 0 } asked && asked.TrimEnd('/') != resource ? "invalid_target"
            : null;

    /// <summary>Whether the app that brings the code back is the one that asked for it: only it knows the verifier.</summary>
    public static bool Proves(string? verifier, string challenge)
        => !string.IsNullOrEmpty(verifier)
            && SecureTokens.FixedTimeEquals(WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))), challenge);

    /// <summary>
    /// What a renewal key leads to. Each is replaced when used, and an app's servers may use the same one twice at nearly
    /// the same moment, so for <paramref name="grace"/> after its first use it still gives a new key.
    /// </summary>
    public static ConnectorRenewal Renew(DateTime expiresAt, DateTime? revokedAt, RevokeReason? reason, DateTime now, TimeSpan grace)
        => revokedAt is not { } usedAt ? expiresAt > now ? ConnectorRenewal.Renewed : ConnectorRenewal.Refused
            : reason != RevokeReason.Rotated ? ConnectorRenewal.Refused
            : now - usedAt <= grace ? ConnectorRenewal.Renewed : ConnectorRenewal.ConnectionEnded;
}
