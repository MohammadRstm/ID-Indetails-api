namespace ID_Indetails.api.DTO.Request.Social;

/// <summary>The Social media area's settings, all of them each time.</summary>
public sealed record UpdateSocialSettingsRequest
{
    /// <summary>Whether a picture or video is also kept exactly as it was uploaded.</summary>
    public bool KeepOriginals { get; init; }

    /// <summary>How many days media stays in storage after its post was published, or after its upload if never used.</summary>
    public int RetentionDays { get; init; }
}
