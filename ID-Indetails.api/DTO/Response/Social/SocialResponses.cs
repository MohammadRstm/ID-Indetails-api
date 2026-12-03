using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Response.Social;

/// <param name="MinRetentionDays">The fewest days media can be kept.</param>
/// <param name="MaxRetentionDays">The most days media can be kept.</param>
/// <param name="UpdatedAt">Null while the defaults apply.</param>
/// <param name="Logo">The library picture the editor offers as the company's logo; null when none is chosen.</param>
/// <param name="CaptionSignOff">A closing line the composer can add to a post's text.</param>
public sealed record SocialSettingsResponse(
    bool KeepOriginals,
    int RetentionDays,
    int MinRetentionDays,
    int MaxRetentionDays,
    DateTime? UpdatedAt,
    SocialLogoResponse? Logo,
    string? CaptionSignOff,
    int MaxSignOffLength);

/// <summary>The company's logo, as the editor needs it.</summary>
/// <param name="Url">A short-lived link to the picture itself (its working copy, with its see-through parts kept).</param>
public sealed record SocialLogoResponse(long AssetId, string Name, int? Width, int? Height, string? ThumbnailUrl, string? Url, DateTime LinksExpireAt);

/// <param name="ExternalId">The platform's own id: the Page's, or the Instagram account's.</param>
/// <param name="Username">The Instagram handle, without the @; null for a Page.</param>
/// <param name="StatusNote">What to fix while the status isn't <c>ok</c>.</param>
public sealed record SocialAccountResponse(
    long Id,
    SocialPlatform Platform,
    string ExternalId,
    string Name,
    string? Username,
    SocialAccountStatus Status,
    string? StatusNote,
    DateTime LastCheckedAt);

/// <summary>How many posts Instagram took from Hourline in the last 24 hours, and how many it allows.</summary>
public sealed record SocialQuotaResponse(int Used, int Total);

/// <summary>Where Hourline's connection to Meta stands, as of the last check.</summary>
/// <param name="Configured">False until Meta's app, token and Page are set on the server; nothing else is filled then.</param>
/// <param name="Problems">What stands in the way beyond one account, in words to show. Known only since the API last started.</param>
/// <param name="TokenExpiresAt">When the access token ends; null when it never does, or before a check.</param>
/// <param name="InstagramQuota">Null before a check, or when Instagram can't be published to.</param>
/// <param name="CheckedAt">When Meta was last asked; null before the first check.</param>
public sealed record SocialConnectionResponse(
    bool Configured,
    IReadOnlyList<SocialAccountResponse> Accounts,
    IReadOnlyList<string> Problems,
    DateTime? TokenExpiresAt,
    SocialQuotaResponse? InstagramQuota,
    DateTime? CheckedAt);
