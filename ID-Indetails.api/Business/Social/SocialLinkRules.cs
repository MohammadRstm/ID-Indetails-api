using System.Globalization;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Social;

/// <summary>
/// The tags Hourline writes on a link to the company's website, so a visit can be traced back to the platform and the
/// campaign it came from (docs/social-media.md, "Business outcomes"). One spelling, written and read here only.
/// </summary>
public static class SocialLinkRules
{
    /// <summary>Every campaign tag Hourline writes starts with this; nothing else on the website does.</summary>
    public const string Prefix = "hl-";

    /// <summary>The link in an account's bio, and any link that belongs to no campaign.</summary>
    public const string Bio = "hl-bio";

    public const string Organic = "social";

    public const string Paid = "paid_social";

    public const int MaxPathLength = 200;

    /// <summary>How many days back the visits are read again each day: Google may still add to recent days.</summary>
    public const int ReadDays = 7;

    public static string Source(SocialPlatform platform) => platform == SocialPlatform.Instagram ? "instagram" : "facebook";

    public static SocialPlatform? PlatformOf(string source) => source.Trim().ToLowerInvariant() switch
    {
        "instagram" => SocialPlatform.Instagram,
        "facebook" => SocialPlatform.Facebook,
        _ => null,
    };

    public static string Medium(bool paid) => paid ? Paid : Organic;

    public static string CampaignTag(long? campaignId)
        => campaignId is { } id ? $"{Prefix}c{id.ToString(CultureInfo.InvariantCulture)}" : Bio;

    /// <summary>The content campaign a tag names, or null for the bio tag and anything Hourline didn't write.</summary>
    public static long? CampaignOf(string? tag)
    {
        var text = tag?.Trim().ToLowerInvariant();
        return text is not null && text.StartsWith(Prefix + "c", StringComparison.Ordinal)
            && long.TryParse(text.AsSpan(Prefix.Length + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0
            ? id
            : null;
    }

    /// <summary>Whether Hourline wrote this tag.</summary>
    public static bool IsOurs(string? tag) => tag is not null && (tag.Trim().ToLowerInvariant() is var t) && (t == Bio || CampaignOf(t) is not null);

    /// <summary>
    /// A page of the website as a path: it starts with one slash and carries no query, fragment, host or backslash,
    /// so a tagged link can only ever point at the company's own website.
    /// </summary>
    public static bool IsPath(string? path)
        => string.IsNullOrEmpty(path)
            || (path.Length <= MaxPathLength && path[0] == '/' && !path.StartsWith("//", StringComparison.Ordinal)
                && path.IndexOfAny(['?', '#', '\\', ' ']) < 0 && !path.Any(char.IsControl));

    public static string Url(string origin, string? path, SocialPlatform platform, bool paid, long? campaignId)
        => $"{origin.TrimEnd('/')}{(string.IsNullOrEmpty(path) ? "/" : path)}"
            + $"?utm_source={Source(platform)}&utm_medium={Medium(paid)}&utm_campaign={CampaignTag(campaignId)}";
}
