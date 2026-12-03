using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;

namespace ID_Indetails.api.Services.Social.Implementation;

public sealed class SocialSettingsService(
    ISocialRepository social,
    SocialAssetViews assets,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork,
    IClock clock) : ISocialSettingsService
{
    public async Task<SocialSettingsResponse> GetAsync(CancellationToken cancellationToken = default)
        => await ToResponseAsync(await social.GetSettingsAsync(cancellationToken: cancellationToken), cancellationToken);

    public async Task<SocialSettingsResponse> UpdateAsync(UpdateSocialSettingsRequest request, CancellationToken cancellationToken = default)
    {
        var settings = await ForUpdateAsync(cancellationToken);
        settings.KeepOriginals = request.KeepOriginals;
        settings.RetentionDays = request.RetentionDays;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await ToResponseAsync(settings, cancellationToken);
    }

    public async Task<SocialSettingsResponse> UpdateBrandingAsync(UpdateSocialBrandingRequest request, CancellationToken cancellationToken = default)
    {
        if (request.LogoAssetId is { } logoId)
        {
            var logo = await social.GetAssetAsync(logoId, cancellationToken: cancellationToken);
            if (logo is not { Kind: SocialAssetKind.Photo, Status: SocialAssetStatus.Ready, WorkingKey: not null })
            {
                throw new RequestValidationException(ErrorCodes.ValidationFailed, "logoAssetId", "Choose a ready picture from the library as the logo.");
            }
        }

        var settings = await ForUpdateAsync(cancellationToken);
        settings.LogoAssetId = request.LogoAssetId;
        settings.CaptionSignOff = string.IsNullOrWhiteSpace(request.CaptionSignOff) ? null : request.CaptionSignOff.Trim();
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await ToResponseAsync(settings, cancellationToken);
    }

    /// <summary>The settings row, made now when nothing was saved yet, stamped with who is changing it.</summary>
    private async Task<SocialSettings> ForUpdateAsync(CancellationToken cancellationToken)
    {
        var settings = await social.GetSettingsAsync(forUpdate: true, cancellationToken);
        if (settings is null)
        {
            settings = new SocialSettings();
            social.AddSettings(settings);
        }

        settings.UpdatedAt = clock.UtcNow;
        settings.UpdatedById = currentUser.Id;
        return settings;
    }

    private async Task<SocialSettingsResponse> ToResponseAsync(SocialSettings? saved, CancellationToken cancellationToken)
    {
        var settings = saved ?? new SocialSettings();
        return new SocialSettingsResponse(
            settings.KeepOriginals,
            settings.RetentionDays,
            SocialRules.MinRetentionDays,
            SocialRules.MaxRetentionDays,
            saved?.UpdatedAt,
            await LogoAsync(settings.LogoAssetId, cancellationToken),
            settings.CaptionSignOff,
            SocialRules.MaxSignOffLength);
    }

    private async Task<SocialLogoResponse?> LogoAsync(long? assetId, CancellationToken cancellationToken)
    {
        if (assetId is not { } id || await social.GetAssetAsync(id, cancellationToken: cancellationToken) is not { DeletedAt: null } logo)
        {
            return null;
        }

        var expiresAt = assets.PreviewLinksExpireAt();
        return new SocialLogoResponse(
            logo.Id,
            logo.Name,
            logo.Width,
            logo.Height,
            await assets.PreviewUrlAsync(logo.ThumbKey, $"{logo.Name}.webp", "image/webp", expiresAt, cancellationToken),
            await assets.PreviewUrlAsync(logo.WorkingKey, logo.Name, logo.WorkingContentType ?? "image/png", expiresAt, cancellationToken),
            expiresAt);
    }
}
