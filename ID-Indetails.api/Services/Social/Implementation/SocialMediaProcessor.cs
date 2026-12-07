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
/// and (when originals aren't kept) deletes the original. An item that can't be read fails with a note and leaves
/// nothing in storage. A store that can't be reached leaves the item waiting for the next try. With no item waiting,
/// it makes the next video file a post is waiting for (<see cref="SocialVideoRenderer"/>): both are heavy, so they
/// share the one worker.
/// </summary>
public sealed class SocialMediaProcessor(
    ISocialRepository social,
    IContentStore store,
    SocialVideos videos,
    SocialVideoRenderer renderer,
    IUnitOfWork unitOfWork,
    ILogger<SocialMediaProcessor> logger) : ISocialMediaProcessor
{
    private const string GoneNote = "The file is no longer in storage. Add it again.";
    private const string BrokenNote = "This item couldn't be prepared. Add it again.";

    private sealed record Copies(Stream Working, string ContentType, string Extension, byte[] Thumbnail, int Width, int Height, int? DurationMs);

    public async Task<bool> ProcessNextAsync(CancellationToken cancellationToken = default)
    {
        if (!store.IsAvailable)
        {
            return false;
        }

        if (await social.NextToProcessAsync(cancellationToken) is not { } id)
        {
            return await renderer.MakeNextAsync(cancellationToken);
        }

        var asset = await social.GetAssetAsync(id, forUpdate: true, cancellationToken);
        if (asset is null || asset.Status != SocialAssetStatus.Processing)
        {
            return true;
        }

        try
        {
            if (asset.Kind == SocialAssetKind.Video)
            {
                await PrepareVideoAsync(asset, cancellationToken);
            }
            else
            {
                await PreparePictureAsync(asset, cancellationToken);
            }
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

    private async Task PreparePictureAsync(SocialAsset asset, CancellationToken cancellationToken)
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

        await KeepAsync(
            asset,
            new Copies(new MemoryStream(copies.Working), copies.WorkingContentType, copies.WorkingExtension, copies.Thumbnail, copies.Width, copies.Height, null),
            cancellationToken);
    }

    /// <summary>
    /// A video is worked on as files in a temporary folder, never in memory: its working copy is an MP4 both platforms
    /// take (H.264 with AAC sound, no larger than full HD, with nothing of the phone's data), and its thumbnail a
    /// picture taken a moment in.
    /// </summary>
    private async Task PrepareVideoAsync(SocialAsset asset, CancellationToken cancellationToken)
    {
        if (!videos.IsAvailable)
        {
            await FailAsync(asset, SocialVideoRules.NotSetUpNote, cancellationToken);
            return;
        }

        var folder = Directory.CreateTempSubdirectory("social-video-");
        try
        {
            var input = Path.Combine(folder.FullName, "in");
            bool arrived;
            await using (var file = File.Create(input))
            {
                arrived = asset.OriginalKey is not null && await store.DownloadAsync(asset.OriginalKey, file, cancellationToken);
            }

            if (!arrived)
            {
                await FailAsync(asset, GoneNote, cancellationToken);
                return;
            }

            var video = await videos.ProbeAsync(input, cancellationToken);
            var note = video is null ? videos.NotInstalled ? SocialVideoRules.NotSetUpNote : SocialVideoRules.UnreadableNote
                : video.Seconds > SocialVideoRules.MaxMinutes * 60 ? SocialVideoRules.TooLongNote
                : video.Seconds < SocialVideoRules.MinSeconds ? SocialVideoRules.TooShortNote
                : null;
            if (video is null || note is not null)
            {
                await FailAsync(asset, note!, cancellationToken);
                return;
            }

            var output = Path.Combine(folder.FullName, "working.mp4");
            var poster = await videos.WorkingCopyAsync(input, output, video, cancellationToken)
                ? await videos.PosterAsync(output, folder.FullName, Math.Min(1, video.Seconds / 2), cancellationToken)
                : null;
            if (poster is null || SocialPictures.Copies(poster)?.Thumbnail is not { } thumbnail)
            {
                await FailAsync(asset, SocialVideoRules.UnreadableNote, cancellationToken);
                return;
            }

            await using var working = File.OpenRead(output);
            await KeepAsync(
                asset,
                new Copies(working, SocialMediaRules.VideoContentType, "mp4", thumbnail, video.Width, video.Height, (int)Math.Round(video.Seconds * 1000)),
                cancellationToken);
        }
        finally
        {
            SocialVideoRenderer.Delete(folder, logger);
        }
    }

    /// <summary>Stores the copies and makes the item ready. The original stays only while originals are kept.</summary>
    private async Task KeepAsync(SocialAsset asset, Copies copies, CancellationToken cancellationToken)
    {
        var workingKey = SocialMediaRules.WorkingKey(asset.Id, copies.Extension);
        var thumbKey = SocialMediaRules.ThumbKey(asset.Id);
        var stored = copies.Working.Length + copies.Thumbnail.Length;
        await store.PutAsync(workingKey, copies.Working, copies.ContentType, cancellationToken);
        await store.PutAsync(thumbKey, new MemoryStream(copies.Thumbnail), "image/webp", cancellationToken);

        var settings = await social.GetSettingsAsync(cancellationToken: cancellationToken) ?? new SocialSettings();
        if (settings.KeepOriginals)
        {
            stored += asset.OriginalBytes;
        }
        else if (asset.OriginalKey is not null)
        {
            await store.DeleteAsync(asset.OriginalKey, cancellationToken);
            asset.OriginalKey = null;
        }

        asset.Width = copies.Width;
        asset.Height = copies.Height;
        asset.DurationMs = copies.DurationMs;
        asset.WorkingKey = workingKey;
        asset.WorkingContentType = copies.ContentType;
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
