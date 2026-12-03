using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.ContentStore.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// How a post's video is cut for a reel or a story (docs/social-media.md, "Video"). Saving a cut only writes what is
/// asked for and wakes the library's worker, which makes the file: ffmpeg takes far longer than a request should.
/// </summary>
public sealed class SocialPostVideoService(
    ISocialPostRepository posts,
    ISocialRepository social,
    IContentStore store,
    SocialVideos videos,
    SocialPostChanges changes,
    SocialPostViews views,
    SocialAssetViews assets,
    SocialMediaSignal signal,
    IUnitOfWork unitOfWork,
    IClock clock) : ISocialPostVideoService
{
    private const string NoVideo = "This video isn't in the post.";

    public async Task SaveAsync(long postId, long mediaId, SocialVideoCutRequest request, CancellationToken cancellationToken = default)
    {
        assets.RequireStore();
        if (!videos.IsAvailable)
        {
            throw new ServiceUnavailableException(ErrorCodes.SocialVideoUnavailable, SocialVideoRules.NotSetUpNote);
        }

        var title = string.IsNullOrWhiteSpace(request.Title) ? null : request.Title.Trim();
        if (title is not null && !SocialVideos.CanWrite(title))
        {
            throw new RequestValidationException(
                ErrorCodes.ValidationFailed, "title", "A title can't be written in Arabic or Hebrew yet, or in letters the server's typeface lacks. Put those words in the caption.");
        }

        var cut = new VideoCut(request.Start, request.End, request.Fill, request.CoverAt, title, request.Logo);
        var publishes = (await views.AccessAsync(cancellationToken)).Publish;
        string? replaced;
        await using (var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken))
        {
            var post = await changes.LockedAsync(postId, SocialPostAction.Change, cancellationToken);
            var media = VideoOf(post, mediaId);
            if (media.Asset is not { Status: SocialAssetStatus.Ready, WorkingKey: not null, DurationMs: { } milliseconds, Width: { } width, Height: { } height })
            {
                throw new BusinessRuleException(ErrorCodes.SocialAssetNotReady, "This video isn't ready to be cut yet.");
            }

            var seconds = milliseconds / 1000d;
            var settings = await social.GetSettingsAsync(cancellationToken: cancellationToken);
            SocialVideoRules.CheckCut(cut, seconds, settings?.LogoAssetId is not null).ThrowIfDenied();

            var render = SocialPostViews.VideoFile(media);
            replaced = render?.StorageKey;
            if (SocialVideoRules.IsPlain(cut, seconds) && !SocialVideoRules.NeedsFitting(width, height))
            {
                // nothing to make: the library's own copy goes out
                Drop(media, render);
            }
            else
            {
                if (render is null)
                {
                    render = new SocialRender { Shape = SocialShape.Vertical };
                    media.Renders.Add(render);
                }

                // the key of the file to come: a file made for an earlier cut is no longer this row's
                render.StorageKey = SocialVideoRules.NewKey();
                render.Width = SocialVideoRules.Width;
                render.Height = SocialVideoRules.Height;
                render.SizeBytes = SocialVideoRules.BeingMade;
                render.DesignState = SocialVideoRules.Write(cut);
                render.CreatedAt = clock.UtcNow;
            }

            var before = post.Status;
            await changes.SaveAsync(post, before, changes.Changed(post, publishes, clock.UtcNow), mustStayReady: true, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        if (replaced is not null)
        {
            await SocialAssetService.DeleteObjectsAsync(store, [replaced], cancellationToken);
        }

        signal.Wake();
    }

    public async Task RemoveAsync(long postId, long mediaId, CancellationToken cancellationToken = default)
    {
        var publishes = (await views.AccessAsync(cancellationToken)).Publish;
        string? gone = null;
        await using (var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken))
        {
            var post = await changes.LockedAsync(postId, SocialPostAction.Change, cancellationToken);
            var media = VideoOf(post, mediaId);
            if (SocialPostViews.VideoFile(media) is { } render)
            {
                gone = render.StorageKey;
                Drop(media, render);
                var before = post.Status;
                await changes.SaveAsync(post, before, changes.Changed(post, publishes, clock.UtcNow), mustStayReady: true, cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        if (gone is not null)
        {
            await SocialAssetService.DeleteObjectsAsync(store, [gone], cancellationToken);
        }
    }

    private void Drop(SocialPostMedia media, SocialRender? render)
    {
        if (render is not null)
        {
            media.Renders.Remove(render);
            posts.Remove(render);
        }
    }

    private static SocialPostMedia VideoOf(SocialPost post, long mediaId)
        => post.Media.SingleOrDefault(m => m.Id == mediaId) is { Asset.Kind: SocialAssetKind.Video } media
            ? media
            : throw new NotFoundException(NoVideo);
}
