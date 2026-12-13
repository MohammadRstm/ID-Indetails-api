using System.Security.Cryptography;
using System.Text;

namespace ID_Indetails.api.Business.Demo;

/// <summary>
/// The demo server's access code (docs/demo.md, "Access code"). Codes are compared by their SHA-256, ignoring case, spaces
/// and dashes. A browser that entered the right code gets a cookie signed for the code in force: when the code changes,
/// every cookie of the old one stops working.
/// </summary>
public static class DemoAccessRules
{
    public const string CookieName = "idi_demo_access";

    public const int MinCodeLength = 12;

    // no 0/O or 1/I/L, so a code read out loud or copied by hand comes through
    private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public static string Normalize(string code)
        => new string(code.Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray()).ToUpperInvariant();

    public static string Hash(string code) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Normalize(code))));

    public static bool Matches(string code, string? hash)
        => hash is not null && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(code)), Encoding.ASCII.GetBytes(hash));

    /// <summary>A new code: 16 characters in four groups, e.g. K7QP-2MXD-9TRA-HV4C.</summary>
    public static string NewCode()
    {
        var chars = RandomNumberGenerator.GetItems<char>(Alphabet, 16);
        return string.Join('-', Enumerable.Range(0, 4).Select(i => new string(chars, i * 4, 4)));
    }

    /// <summary>The cookie's value: when it ends, and a signature over that and the code in force.</summary>
    public static string Token(DateTimeOffset expiresAt, string codeHash, string key)
    {
        var expires = expiresAt.ToUnixTimeSeconds();
        return $"{expires}.{Sign(expires, codeHash, key)}";
    }

    public static bool ValidToken(string? token, DateTimeOffset now, string? codeHash, string key)
    {
        if (codeHash is null || token is null || token.Split('.') is not [var expiresText, var signature]
            || !long.TryParse(expiresText, out var expires) || expires <= now.ToUnixTimeSeconds())
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(signature), Encoding.ASCII.GetBytes(Sign(expires, codeHash, key)));
    }

    private static string Sign(long expires, string codeHash, string key)
        => Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes($"demo-access|{expires}|{codeHash}")));
}
