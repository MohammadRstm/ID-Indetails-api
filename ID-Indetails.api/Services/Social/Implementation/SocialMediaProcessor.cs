using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.ContentStore.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// Prepares a new library item: reads its original from the content store, makes the working copy and the thumbnail,
/// and (when originals aren't kept) deletes the original. A picture that can't be read fails with a note and leaves
/// nothing in storage. A store that can't be reached leaves the item waiting for the next try.
/// </summary>
public sealed class SocialMediaProcessor(
    ISocialRepository social,
    IContentStore store,
    IUnitOfWork unitOfWork,
    ILogger<SocialMediaProcessor> logger) : ISocialMediaProcessor
{
    private const string GoneNote = "The file is no longer in storage. Add it again.";
    private const string BrokenNote = "This item couldn't be prepared. Add it again.";

    public async Task<bool> ProcessNextAsync(CancellationToken cancellationToken = default)
    {
        if (!store.IsAvailable || await social.NextToProcessAsync(cancellationToken) is not { } id)
        {
            return false;
        }

        var asset = await social.GetAssetAsync(id, forUpdate: true, cancellationToken);
        if (asset is null || asset.Status != SocialAssetStatus.Processing)
        {
            return true;
        }

        try
        {
            await PrepareAsync(asset, cancellationToken);
        }
        catch (Exception exception) when (exception is not (ServiceUnavailableException or OperationCanceledException))
        {
            // one item that can't be prepared must not hold up the ones behind it
            logger.LogError(exception, "Library item {AssetId} couldn't be prepared.", asset.Id);
            await FailAsync(asset, BrokenNote, cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task PrepareAsync(SocialAsset asset, CancellationToken cancellationToken)
    {
        using var original = new MemoryStream();
        if (asset.OriginalKey is null || !await store.DownloadAsync(asset.OriginalKey, original, cancellationToken))
        {
            await FailAsync(asset, GoneNote, cancellationToken);
            return;
        }

        var copies = SocialPictures.Copies(original.ToArray());
        if (copies is null)
        {
            await FailAsync(asset, SocialMediaRules.UnreadableNote, cancellationToken);
            return;
        }

        var workingKey = SocialMediaRules.WorkingKey(asset.Id, copies.WorkingExtension);
        var thumbKey = SocialMediaRules.ThumbKey(asset.Id);
        await store.PutAsync(workingKey, new MemoryStream(copies.Working), copies.WorkingContentType, cancellationToken);
        await store.PutAsync(thumbKey, new MemoryStream(copies.Thumbnail), "image/webp", cancellationToken);

        var stored = (long)copies.Working.Length + copies.Thumbnail.Length;
        var settings = await social.GetSettingsAsync(cancellationToken: cancellationToken) ?? new SocialSettings();
        if (settings.KeepOriginals)
        {
            stored += asset.OriginalBytes;
        }
        else
        {
            await store.DeleteAsync(asset.OriginalKey, cancellationToken);
            asset.OriginalKey = null;
        }

        asset.Width = copies.Width;
        asset.Height = copies.Height;
        asset.WorkingKey = workingKey;
        asset.WorkingContentType = copies.WorkingContentType;
        asset.ThumbKey = thumbKey;
        asset.StoredBytes = stored;
        asset.Status = SocialAssetStatus.Ready;
    }

    /// <summary>A failed item keeps nothing in storage: whatever it held is deleted.</summary>
    private async Task FailAsync(SocialAsset asset, string note, CancellationToken cancellationToken)
    {
        await SocialAssetService.DeleteObjectsAsync(store, SocialAssetService.Keys(asset), cancellationToken);
        asset.OriginalKey = null;
        asset.WorkingKey = null;
        asset.ThumbKey = null;
        asset.StoredBytes = 0;
        asset.Status = SocialAssetStatus.Failed;
        asset.FailureNote = note;
    }
}
