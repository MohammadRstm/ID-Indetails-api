using System.ComponentModel.DataAnnotations;

namespace ID_Indetails.api.Configuration.Options;

/// <summary>How the social media library works with the content store (docs/social-media.md, "The library").</summary>
public sealed class SocialMediaOptions
{
    public const string SectionName = "Social:Media";

    /// <summary>The background worker that makes working copies and thumbnails. The integration tests switch it off and process by hand.</summary>
    public bool WorkerEnabled { get; init; } = true;

    /// <summary>The hourly clean-up of abandoned uploads and of media kept past its days. The integration tests switch it off.</summary>
    public bool CleanupEnabled { get; init; } = true;

    /// <summary>How long a link to send one part of a file works.</summary>
    [Range(5, 1440)]
    public int PartLinkMinutes { get; init; } = 60;

    /// <summary>How long a thumbnail's or working copy's link works: the library keeps a page open that long.</summary>
    [Range(5, 1440)]
    public int PreviewLinkMinutes { get; init; } = 60;

    /// <summary>How long a link to download a file works.</summary>
    [Range(1, 60)]
    public int DownloadLinkMinutes { get; init; } = 5;

    /// <summary>An upload nothing happened to for this long is abandoned.</summary>
    [Range(1, 144)]
    public int UploadInactivityHours { get; init; } = 24;
}
