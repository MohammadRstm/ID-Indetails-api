using System.ComponentModel.DataAnnotations;

namespace ID_Indetails.api.Configuration.Options;

/// <summary>How posts go out to the platforms (docs/social-media.md, "Publishing").</summary>
public sealed class SocialPublishingOptions
{
    public const string SectionName = "Social:Publishing";

    /// <summary>The job that sends due posts. The integration tests switch it off and run it by hand.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>
    /// The API's own address as the internet sees it, used only when the content store hands out links that start with
    /// "/" (the local store, in development): a platform downloads each picture from a link, so it must reach one.
    /// Empty in production, where the store's links are whole already.
    /// </summary>
    [Url]
    public string? PublicBaseUrl { get; init; }

    /// <summary>How long a platform has to download a picture from its link.</summary>
    [Range(5, 1440)]
    public int MediaLinkMinutes { get; init; } = 60;

    /// <summary>How many times a target is tried when the platform can't be reached, before it fails.</summary>
    [Range(1, 10)]
    public int MaxAttempts { get; init; } = 3;

    /// <summary>A target left "publishing" this long was cut off by a restart, and is picked up again.</summary>
    [Range(2, 240)]
    public int StaleAfterMinutes { get; init; } = 10;

    /// <summary>
    /// A scheduled post found this long after its time (the API was down) isn't sent: it is marked missed and its
    /// people are told.
    /// </summary>
    [Range(5, 1440)]
    public int LateAfterMinutes { get; init; } = 60;

    /// <summary>The daily look at the connection to Meta. The integration tests switch it off and run it by hand.</summary>
    public bool ConnectionCheckEnabled { get; init; } = true;

    /// <summary>The most pictures an Instagram post takes. Meta's pages say 10 in places and 20 in others; 10 is safe.</summary>
    [Range(2, 20)]
    public int InstagramPictures { get; init; } = 10;

    /// <summary>The longest reel Facebook takes, in seconds. Its developer pages say 90; the first real reels settle it.</summary>
    [Range(15, 900)]
    public int FacebookReelSeconds { get; init; } = 90;

    /// <summary>
    /// A post scheduled with a notice (through Proton, without an approval) goes out no sooner than this after it is
    /// scheduled, so whoever is told has time to move it back to drafts.
    /// </summary>
    [Range(1, 1440)]
    public int NoticeLeadMinutes { get; init; } = 30;

    /// <summary>How many posts one person may schedule with a notice in a company day.</summary>
    [Range(1, 500)]
    public int NoticePostsPerDay { get; init; } = 50;
}
