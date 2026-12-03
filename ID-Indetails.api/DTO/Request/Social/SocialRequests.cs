namespace ID_Indetails.api.DTO.Request.Social;

/// <summary>The Social media area's settings, all of them each time.</summary>
public sealed record UpdateSocialSettingsRequest
{
    /// <summary>Whether a picture or video is also kept exactly as it was uploaded.</summary>
    public bool KeepOriginals { get; init; }

    /// <summary>How many days media stays in storage after its post was published, or after its upload if never used.</summary>
    public int RetentionDays { get; init; }
}

/// <summary>What the Social media area adds to its posts: the logo the editor offers and a closing line for captions. Both each time.</summary>
public sealed record UpdateSocialBrandingRequest
{
    /// <summary>A ready picture of the library; null for no logo.</summary>
    public long? LogoAssetId { get; init; }

    /// <summary>Up to 500 characters; empty clears it.</summary>
    public string? CaptionSignOff { get; init; }
}
