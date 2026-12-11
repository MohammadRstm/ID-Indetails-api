using System.Text.RegularExpressions;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Social;

/// <summary>
/// The website's enquiries as Hourline keeps them (docs/social-media.md, "Enquiries"): which tags of a visitor's
/// address are worth keeping, where a client found the company, and how long someone's details stay.
/// </summary>
public static partial class SocialEnquiryRules
{
    public const int MaxSourceLength = 40;
    public const int MaxCampaignLength = 100;

    /// <summary>An enquiry nobody linked to a client is deleted this long after it arrived.</summary>
    public const int KeepMonths = 12;

    /// <summary>How much of a message a list row shows.</summary>
    public const int MessageStart = 160;

    /// <summary>
    /// A tag as it is kept: trimmed and lower-cased, or null when it is empty, too long or anything but letters, digits,
    /// dot, dash and underscore. The tags come from the visitor's own address bar, so a bad one is dropped, never refused:
    /// no real message is lost to a mangled link.
    /// </summary>
    public static string? Tag(string? value, int maxLength)
    {
        var text = value?.Trim().ToLowerInvariant();
        return !string.IsNullOrEmpty(text) && text.Length <= maxLength && Plain().IsMatch(text) ? text : null;
    }

    /// <summary>How a client that an enquiry became found the company: the platform its link named, else the website.</summary>
    public static ClientSource SourceOf(string? source) => source is null ? ClientSource.Website : SocialLinkRules.PlatformOf(source) switch
    {
        SocialPlatform.Instagram => ClientSource.Instagram,
        SocialPlatform.Facebook => ClientSource.Facebook,
        _ => ClientSource.Website,
    };

    /// <summary>The moment before which an unlinked enquiry is deleted.</summary>
    public static DateTime DeleteBefore(DateTime now) => now.AddMonths(-KeepMonths);

    public static string Start(string message)
        => message.Length <= MessageStart ? message : message[..MessageStart].TrimEnd() + "…";

    [GeneratedRegex("^[a-z0-9][a-z0-9_.-]*$")]
    private static partial Regex Plain();
}
