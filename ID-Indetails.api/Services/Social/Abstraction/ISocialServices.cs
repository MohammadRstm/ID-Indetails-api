using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;

namespace ID_Indetails.api.Services.Social.Abstraction;

/// <summary>The Social media area's settings: whether originals are kept, and how long media stays in storage.</summary>
public interface ISocialSettingsService
{
    /// <summary>The settings in force: the saved ones, or the defaults while nothing was saved.</summary>
    Task<SocialSettingsResponse> GetAsync(CancellationToken cancellationToken = default);

    Task<SocialSettingsResponse> UpdateAsync(UpdateSocialSettingsRequest request, CancellationToken cancellationToken = default);

    /// <summary>Sets the logo the editor offers and the closing line the composer can add to a post's text.</summary>
    Task<SocialSettingsResponse> UpdateBrandingAsync(UpdateSocialBrandingRequest request, CancellationToken cancellationToken = default);
}

/// <summary>Hourline's connection to Meta: the Facebook Page and the Instagram account it publishes to.</summary>
public interface ISocialConnectionService
{
    /// <summary>Where the connection stood at the last check. Meta isn't asked.</summary>
    Task<SocialConnectionResponse> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Asks Meta about the token, the Page and the Instagram account, and keeps what it answers. Nothing is published.
    /// <c>503 social_not_configured</c> until the server's settings are in; <c>503 social_unavailable</c> when Meta can't be reached.
    /// </summary>
    Task<SocialConnectionResponse> CheckAsync(CancellationToken cancellationToken = default);
}

/// <summary>The letter that asks a client whether their project may be shown on the company's social media.</summary>
public interface ISocialPermissionLetterService
{
    Task<ID_Indetails.api.Services.Documents.Abstraction.PdfFile> PdfAsync(SocialPermissionLetterRequest letter, CancellationToken cancellationToken = default);

    /// <summary>Emails the letter with its PDF attached. Nothing is kept of it.</summary>
    Task SendAsync(SendSocialPermissionLetterRequest request, CancellationToken cancellationToken = default);
}
