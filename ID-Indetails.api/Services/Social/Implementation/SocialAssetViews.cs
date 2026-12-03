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
    ISocialPostRepository posts,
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

    /// <summary>A short-lived link that shows a stored picture in the page; null when it has none or there is no store.</summary>
    public async Task<string?> PreviewUrlAsync(string? key, string name, string contentType, DateTime expiresAt, CancellationToken cancellationToken)
        => key is not null && store.IsAvailable
            ? await store.GetDownloadUrlAsync(key, name, contentType, inline: true, expiresAt, cancellationToken)
            : null;

    public async Task<IReadOnlyList<SocialAssetResponse>> ToResponsesAsync(IReadOnlyList<SocialAssetRow> rows, CancellationToken cancellationToken)
    {
        var settings = await social.GetSettingsAsync(cancellationToken: cancellationToken);
        var retentionDays = settings?.RetentionDays ?? SocialSettings.DefaultRetentionDays;
        var expiresAt = PreviewLinksExpireAt();
        var uses = await posts.AssetUsesAsync(rows.Select(r => r.Asset.Id).ToList(), cancellationToken);
        var responses = new List<SocialAssetResponse>(rows.Count);
        foreach (var row in rows)
        {
            var asset = row.Asset;
            var use = uses.GetValueOrDefault(asset.Id);
            // the company's logo is kept like a picture in a post that hasn't gone out
            var inUse = (use?.InOpenPost ?? false) || asset.Id == settings?.LogoAssetId;
            responses.Add(new SocialAssetResponse(
                asset.Id,
                asset.Kind,
                asset.Status,
                asset.FailureNote,
                asset.Source,
                asset.Name,
                asset.Width,
                asset.Height,
                asset.DurationMs / 1000d,
                asset.OriginalBytes,
                asset.StoredBytes,
                asset.OriginalKey is not null,
                asset.Note,
                asset.Credit,
                row.UploaderName is null ? null : new PersonRefResponse(asset.UploadedById, row.UploaderName),
                asset.CreatedAt,
                inUse,
                inUse || asset.FilesDeletedAt is not null
                    ? null
                    : SocialMediaRules.DeletesOn(
                        clock.ToCompanyDate(asset.CreatedAt),
                        use?.LastPublishedAt is { } published ? clock.ToCompanyDate(published) : null,
                        retentionDays),
                await PreviewUrlAsync(asset.ThumbKey, $"{asset.Name}.webp", "image/webp", expiresAt, cancellationToken)));
        }

        return responses;
    }

    public async Task<SocialAssetResponse> ToResponseAsync(long assetId, CancellationToken cancellationToken)
    {
        var row = await social.GetAssetRowAsync(assetId, cancellationToken) ?? throw new NotFoundException("Library item not found.");
        return (await ToResponsesAsync([row], cancellationToken))[0];
    }
}
