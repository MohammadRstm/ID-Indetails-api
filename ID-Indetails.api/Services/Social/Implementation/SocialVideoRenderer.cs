using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.ContentStore.Abstraction;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// Makes a post's video ready for a reel or a story (docs/social-media.md, "Video"): the cut someone saved, or, for a
/// video waiting to go out that nobody cut and that isn't 9:16, the whole of it on a black ground. A file's row is
/// written first, with the key its file will have and a size of 0; this fills it in. ffmpeg works outside any
/// transaction, and its result is kept only if the row still asks for it: a cut changed meanwhile has a new key.
/// </summary>
public sealed class SocialVideoRenderer(
    ISocialPostRepository posts,
    ISocialRepository social,
    IContentStore store,
    SocialVideos videos,
    SocialNotifier notifier,
    IUnitOfWork unitOfWork,
    IClock clock,
    ILogger<SocialVideoRenderer> logger)
{
    /// <summary>Makes the next file that is waited for. False when none is, or videos aren't set up on this server.</summary>
    public async Task<bool> MakeNextAsync(CancellationToken cancellationToken)
    {
        if (!videos.IsAvailable)
        {
            return false;
        }

        var renderId = await posts.NextVideoRenderAsync(cancellationToken);
        if (renderId is null)
        {
            if (await posts.NextVideoToFitAsync(cancellationToken) is not { } waiting)
            {
                return false;
            }

            renderId = await QueueFitAsync(waiting, cancellationToken);
        }

        if (renderId is { } id && await posts.GetVideoJobAsync(id, cancellationToken) is { } job)
        {
            await MakeAsync(job, cancellationToken);
        }

        return true;
    }

    /// <summary>Asks for the automatic file of a video nobody cut, unless a cut was saved a moment ago.</summary>
    private async Task<long?> QueueFitAsync(SocialVideoToFit waiting, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await posts.LockAsync(waiting.PostId, cancellationToken);
        var post = await posts.GetAsync(waiting.PostId, forUpdate: true, cancellationToken);
        var media = post?.Media.SingleOrDefault(m => m.Id == waiting.MediaId);
        if (media is null || media.Renders.Any(r => r.Shape == SocialShape.Vertical))
        {
            return null;
        }

        var render = new SocialRender
        {
            Shape = SocialShape.Vertical,
            StorageKey = SocialVideoRules.NewKey(),
            Width = SocialVideoRules.Width,
            Height = SocialVideoRules.Height,
            SizeBytes = SocialVideoRules.BeingMade,
            CreatedAt = clock.UtcNow,
        };
        media.Renders.Add(render);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return render.Id;
    }

    private async Task MakeAsync(SocialVideoJob job, CancellationToken cancellationToken)
    {
        long size;
        try
        {
            size = await RenderAsync(job, cancellationToken);
        }
        catch (Exception exception) when (exception is not (ServiceUnavailableException or OperationCanceledException))
        {
            // one file that can't be made must not hold up the ones behind it
            logger.LogError(exception, "The video of post {PostId} couldn't be made ready.", job.PostId);
            size = SocialVideoRules.CouldNotBeMade;
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await posts.LockAsync(job.PostId, cancellationToken);
        var render = await posts.GetRenderAsync(job.RenderId, cancellationToken);
        if (render is null || render.StorageKey != job.StorageKey)
        {
            // the cut was changed or dropped while this was made: nothing points at the file any more
            await SocialAssetService.DeleteObjectsAsync(store, [job.StorageKey], cancellationToken);
            return;
        }

        render.SizeBytes = size;
        render.CreatedAt = clock.UtcNow;
        // the post's open pages show the video as ready
        await notifier.ChangedAsync(cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>Makes the file and stores it under the row's key. Returns its size, or that it couldn't be made.</summary>
    private async Task<long> RenderAsync(SocialVideoJob job, CancellationToken cancellationToken)
    {
        if (job.WorkingKey is null || job.DurationMs is not { } milliseconds)
        {
            return SocialVideoRules.CouldNotBeMade;
        }

        var cut = SocialVideoRules.Read(job.DesignState) ?? new VideoCut();
        var folder = Directory.CreateTempSubdirectory("social-video-");
        try
        {
            var input = Path.Combine(folder.FullName, "in.mp4");
            await using (var file = File.Create(input))
            {
                if (!await store.DownloadAsync(job.WorkingKey, file, cancellationToken))
                {
                    return SocialVideoRules.CouldNotBeMade;
                }
            }

            var output = Path.Combine(folder.FullName, "out.mp4");
            var logo = cut.Logo ? await LogoAsync(cancellationToken) : null;
            if (!await videos.RenderAsync(input, output, folder.FullName, cut, milliseconds / 1000d, logo, cancellationToken))
            {
                return SocialVideoRules.CouldNotBeMade;
            }

            await using var made = File.OpenRead(output);
            await store.PutAsync(job.StorageKey, made, SocialMediaRules.VideoContentType, cancellationToken);
            return made.Length;
        }
        finally
        {
            Delete(folder, logger);
        }
    }

    /// <summary>The company's logo as the library keeps it; null when none is set or its file is gone.</summary>
    private async Task<byte[]?> LogoAsync(CancellationToken cancellationToken)
    {
        var settings = await social.GetSettingsAsync(cancellationToken: cancellationToken);
        if (settings?.LogoAssetId is not { } logoId || (await social.GetAssetAsync(logoId, cancellationToken: cancellationToken))?.WorkingKey is not { } key)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        return await store.DownloadAsync(key, buffer, cancellationToken) ? buffer.ToArray() : null;
    }

    public static void Delete(DirectoryInfo folder, ILogger logger)
    {
        try
        {
            folder.Delete(recursive: true);
        }
        catch (IOException exception)
        {
            logger.LogWarning(exception, "A video's temporary folder couldn't be deleted.");
        }
    }
}
