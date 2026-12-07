using System.ComponentModel.DataAnnotations;

namespace ID_Indetails.api.Configuration.Options;

/// <summary>
/// The company's Meta app and the access token Hourline publishes with to its Facebook Page and the Instagram account
/// linked to it (docs/social-media.md, "Setting it up"). Off unless switched on with all four values. The secret and
/// the token come from user secrets locally and from <c>Social__Meta__AppSecret</c> and
/// <c>Social__Meta__AccessToken</c> in production; they are never stored in the database or logged.
/// </summary>
public sealed class MetaOptions
{
    public const string SectionName = "Social:Meta";

    public bool Enabled { get; init; }

    /// <summary>The Meta app's ID (App Dashboard, App settings, Basic).</summary>
    public string AppId { get; init; } = string.Empty;

    /// <summary>**Secret.** The Meta app's secret.</summary>
    public string AppSecret { get; init; } = string.Empty;

    /// <summary>**Secret.** The system user's access token, or a Page access token that doesn't expire.</summary>
    public string AccessToken { get; init; } = string.Empty;

    /// <summary>The Facebook Page's ID. The Instagram account is the one linked to it.</summary>
    public string PageId { get; init; } = string.Empty;

    /// <summary>The Graph API version every call names, such as <c>v27.0</c>. Meta keeps a version for about two years.</summary>
    [RegularExpression(@"^v\d{1,3}\.\d$")]
    public string GraphVersion { get; init; } = "v27.0";

    /// <summary>How long one call to Meta may take.</summary>
    [Range(1, 60)]
    public int TimeoutSeconds { get; init; } = 15;

    /// <summary>How long Facebook may take to fetch a video it is handed, which is one call that takes as long as the download.</summary>
    [Range(15, 900)]
    public int UploadTimeoutSeconds { get; init; } = 180;

    /// <summary>What is missing or malformed while <see cref="Enabled"/> is on; null when it can be used.</summary>
    public string? Problem()
        => !Enabled ? null
            : !IsNumber(AppId) ? "Social:Meta:AppId must be the Meta app's ID (a number) when Social:Meta is enabled."
            : string.IsNullOrWhiteSpace(AppSecret) ? "Social:Meta:AppSecret must be set when Social:Meta is enabled."
            : string.IsNullOrWhiteSpace(AccessToken) ? "Social:Meta:AccessToken must be set when Social:Meta is enabled."
            : !IsNumber(PageId) ? "Social:Meta:PageId must be the Facebook Page's ID (a number) when Social:Meta is enabled."
            : null;

    private static bool IsNumber(string value) => value.Length is > 0 and <= 32 && value.All(char.IsAsciiDigit);
}
