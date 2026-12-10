using System.Security.Cryptography;
using System.Text;

namespace ID_Indetails.api.Business.Research;

/// <summary>
/// Web addresses found by a research service (docs/research.md, "Addresses"). Two results are the same page when they
/// share a canonical key: no scheme, the host in lower case without <c>www.</c> or <c>m.</c>, no fragment, no tracking
/// parameters, the rest of the query sorted, no trailing slash.
/// </summary>
public static class ResearchUrls
{
    public const int MaxLength = 2048;

    private static readonly string[] TrackingPrefixes = ["utm_", "mc_"];

    private static readonly HashSet<string> TrackingNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "fbclid", "gclid", "igshid", "mibextid", "ref", "si", "spm",
    };

    /// <summary>An absolute http or https address no longer than <see cref="MaxLength"/>.</summary>
    public static bool IsWebAddress(string? url)
        => !string.IsNullOrWhiteSpace(url)
           && url.Length <= MaxLength
           && Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
           && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    public static string Canonical(string url)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return url.Trim().ToLowerInvariant();
        var host = SiteOf(uri.Host);
        var query = string.Join("&", uri.Query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => !IsTracking(p.Split('=')[0]))
            .Order(StringComparer.Ordinal));
        var path = Uri.UnescapeDataString(uri.AbsolutePath).TrimEnd('/');
        return host + path + (query.Length > 0 ? "?" + query : "");
    }

    /// <summary>SHA-256 of a canonical key in lower-case hex: the key's unique, indexable stand-in.</summary>
    public static string Hash(string canonical) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));

    /// <summary>The address's host in lower case, without <c>www.</c> or <c>m.</c>; empty when it isn't an address.</summary>
    public static string Host(string url)
        => Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) ? SiteOf(uri.Host) : "";

    /// <summary>Whether <paramref name="host"/> is <paramref name="domain"/> or one of its subdomains.</summary>
    public static bool IsOnSite(string host, string domain)
        => host.Length > 0 && domain.Length > 0
           && (host == domain || host.EndsWith("." + domain, StringComparison.Ordinal));

    private static string SiteOf(string host)
    {
        var lower = host.ToLowerInvariant();
        if (lower.StartsWith("www.", StringComparison.Ordinal)) lower = lower[4..];
        if (lower.StartsWith("m.", StringComparison.Ordinal)) lower = lower[2..];
        return lower;
    }

    private static bool IsTracking(string name)
        => TrackingNames.Contains(name) || TrackingPrefixes.Any(t => name.StartsWith(t, StringComparison.OrdinalIgnoreCase));
}
