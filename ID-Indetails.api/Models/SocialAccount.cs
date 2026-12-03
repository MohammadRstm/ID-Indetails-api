using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Models;

/// <summary>
/// A platform account the company posts to: its Facebook Page, or the Instagram account linked to it. Written by the
/// connection check from what the platform answers. It never holds a token: those stay in the server's settings.
/// </summary>
public class SocialAccount
{
    public long Id { get; set; }

    public SocialPlatform Platform { get; set; }

    /// <summary>The platform's own id: the Page's, or the Instagram account's.</summary>
    public string ExternalId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>The Instagram handle, without the @. A Page has none.</summary>
    public string? Username { get; set; }

    public SocialAccountStatus Status { get; set; }

    /// <summary>What to fix, in words safe to show, while the status isn't <see cref="SocialAccountStatus.Ok"/>.</summary>
    public string? StatusNote { get; set; }

    public DateTime LastCheckedAt { get; set; }

    public DateTime CreatedAt { get; set; }
}
