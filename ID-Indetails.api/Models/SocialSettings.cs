namespace ID_Indetails.api.Models;

/// <summary>
/// The Social media area's settings. One row at most (a CHECK pins <see cref="Id"/> to 1); until it is saved the
/// defaults below apply.
/// </summary>
public class SocialSettings
{
    public const byte SingletonId = 1;

    public const int DefaultRetentionDays = 90;

    public byte Id { get; set; } = SingletonId;

    /// <summary>Whether a picture or video is also kept exactly as it was uploaded, beside its working copy.</summary>
    public bool KeepOriginals { get; set; } = true;

    /// <summary>
    /// How many days media stays in storage after its post was published, or after it was uploaded if it was never used.
    /// </summary>
    public int RetentionDays { get; set; } = DefaultRetentionDays;

    /// <summary>The library picture the editor offers as the company's logo. Kept in the library for as long as it is the logo.</summary>
    public long? LogoAssetId { get; set; }

    /// <summary>A closing line the composer can add to a post's text (a slogan, how to reach the company, its usual hashtags).</summary>
    public string? CaptionSignOff { get; set; }

    /// <summary>The most one boost may spend in all, in the ad account's currency; null for no cap.</summary>
    public decimal? AdCapPerBoost { get; set; }

    /// <summary>
    /// The most the boosts started in one calendar month may plan to spend, in the ad account's currency; null for no cap.
    /// The month's real spend reaching it tells the super admins.
    /// </summary>
    public decimal? AdCapPerMonth { get; set; }

    public DateTime UpdatedAt { get; set; }

    public long? UpdatedById { get; set; }
}
