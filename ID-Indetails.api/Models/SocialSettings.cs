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

    public DateTime UpdatedAt { get; set; }

    public long? UpdatedById { get; set; }
}
