using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.ContentStore.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>Turns library items into what the API answers, with short-lived links to their thumbnails.</summary>
public sealed class SocialAssetViews(
    ISocialRepository social,
    IContentStore store,
    IClock clock,
    IOptions<SocialMediaOptions> options)
{
    public const string StoreMissing = "File storage isn't set up yet, so the library can't take or show media. Ask the developer to configure it.";

    public void RequireStore()
    {
        if (!store.IsAvailable)
        {
            throw new ServiceUnavailableException(ErrorCodes.ContentStorageUnavailable, StoreMissing);
        }
    }

    public DateTime PreviewLinksExpireAt() => clock.UtcNow.AddMinutes(options.Value.PreviewLinkMinutes);

    public async Task<int> RetentionDaysAsync(CancellationToken cancellationToken)
        => (await social.GetSettingsAsync(cancellationToken: cancellationToken))?.RetentionDays ?? SocialSettings.DefaultRetentionDays;

    public async Task<SocialAssetResponse> ToResponseAsync(SocialAssetRow row, int retentionDays, DateTime linksExpireAt, CancellationToken cancellationToken)
    {
        var asset = row.Asset;
        var thumbnail = asset.ThumbKey is { } key && store.IsAvailable
            ? await store.GetDownloadUrlAsync(key, $"{asset.Name}.webp", "image/webp", inline: true, linksExpireAt, cancellationToken)
            : null;
        return new SocialAssetResponse(
            asset.Id,
            asset.Kind,
            asset.Status,
            asset.FailureNote,
            asset.Source,
            asset.Name,
            asset.Width,
            asset.Height,
            asset.OriginalBytes,
            asset.StoredBytes,
            asset.OriginalKey is not null,
            asset.Note,
            asset.Credit,
            row.UploaderName is null ? null : new PersonRefResponse(asset.UploadedById, row.UploaderName),
            asset.CreatedAt,
            asset.FilesDeletedAt is null ? SocialMediaRules.DeletesOn(clock.ToCompanyDate(asset.CreatedAt), retentionDays) : null,
            thumbnail);
    }

    public async Task<SocialAssetResponse> ToResponseAsync(long assetId, CancellationToken cancellationToken)
    {
        var row = await social.GetAssetRowAsync(assetId, cancellationToken) ?? throw new NotFoundException("Library item not found.");
        return await ToResponseAsync(row, await RetentionDaysAsync(cancellationToken), PreviewLinksExpireAt(), cancellationToken);
    }
}
