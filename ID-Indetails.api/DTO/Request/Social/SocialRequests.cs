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

/// <summary>
/// The letter that asks a client whether their project may be shown on the company's social media. Everything on it is
/// typed by whoever writes it.
/// </summary>
public sealed record SocialPermissionLetterRequest
{
    /// <summary>Who the letter is to, as it should read.</summary>
    public string ClientName { get; init; } = string.Empty;

    public string ProjectTitle { get; init; } = string.Empty;

    /// <summary>What would be shown: "photographs of the finished house and a short description of its design".</summary>
    public string WhatIsShared { get; init; } = string.Empty;

    /// <summary>Where it would be shown.</summary>
    public IReadOnlyList<ID_Indetails.api.Enums.SocialPlatform> Platforms { get; init; } = [];

    /// <summary>How the client would be named, if at all. Empty says they wouldn't be.</summary>
    public string? Credit { get; init; }

    /// <summary>The day an answer is hoped for by, if any.</summary>
    public DateOnly? ReplyBy { get; init; }
}

/// <summary>Emails the permission letter, with the PDF attached.</summary>
public sealed record SendSocialPermissionLetterRequest
{
    public SocialPermissionLetterRequest Letter { get; init; } = new();

    /// <summary>The client's email address.</summary>
    public string To { get; init; } = string.Empty;

    /// <summary>A few words of the sender's own, shown before the letter's text. Up to 1,000 characters.</summary>
    public string? Message { get; init; }
}
