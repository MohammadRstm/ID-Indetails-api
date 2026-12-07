using System.Text.Json;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.ContentStore.Abstraction;
using ID_Indetails.api.Services.Files.Implementation;
using ID_Indetails.api.Services.Social.Abstraction;
using SkiaSharp;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// A post picture edited by hand (docs/social-media.md, "The image editor"). The editor works in the browser on the
/// picture's working copy and sends back the result for one shape, with its own saved state so the edit can be carried
/// on later. The API checks the shape, makes the result ready exactly as it makes an automatic one (a JPEG the
/// platforms take, with nothing of the file's own data left in it), and keeps it as that picture's ready file.
/// </summary>
public sealed class SocialPostPictureService(
    ISocialPostRepository posts,
    IContentStore store,
    SocialPostChanges changes,
    SocialPostViews views,
    SocialAssetViews assets,
    IUnitOfWork unitOfWork,
    IClock clock) : ISocialPostPictureService
{
    private const string NoPicture = "This picture isn't in the post.";

    public async Task<SocialRenderDetailResponse> GetAsync(long postId, long mediaId, SocialShape shape, CancellationToken cancellationToken = default)
    {
        var post = await posts.GetAsync(postId, cancellationToken: cancellationToken) ?? throw new NotFoundException(SocialPostChanges.NotFound);
        var render = post.Media.SingleOrDefault(m => m.Id == mediaId && m.Asset.Kind == SocialAssetKind.Photo)?.Renders.FirstOrDefault(r => r.Shape == shape)
            ?? throw new NotFoundException("This picture hasn't been made ready for that shape yet.");
        var expiresAt = views.LinksExpireAt();
        return new SocialRenderDetailResponse(
            render.Shape, render.Width, render.Height, render.DesignState is not null,
            await views.RenderUrlAsync(render, expiresAt, cancellationToken), render.DesignState, expiresAt);
    }

    public async Task SaveAsync(
        long postId, long mediaId, SocialShape shape, Stream picture, string? designState, CancellationToken cancellationToken = default)
    {
        assets.RequireStore();
        var made = await ReadAsync(picture, shape, cancellationToken);
        var state = StateOf(designState);
        var publishes = (await views.AccessAsync(cancellationToken)).Publish;
        var key = SocialRenderer.NewKey();
        await store.PutAsync(key, new MemoryStream(made.Jpeg), SocialRenderer.ContentType, cancellationToken);
        string? replaced;
        try
        {
            await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
            var post = await changes.LockedAsync(postId, SocialPostAction.Change, cancellationToken);
            var media = PictureOf(post, mediaId);
            var render = media.Renders.FirstOrDefault(r => r.Shape == shape);
            replaced = render?.StorageKey;
            if (render is null)
            {
                render = new SocialRender { Shape = shape };
                media.Renders.Add(render);
            }

            var now = clock.UtcNow;
            render.StorageKey = key;
            render.Width = made.Width;
            render.Height = made.Height;
            render.SizeBytes = made.Jpeg.Length;
            render.DesignState = state;
            render.CreatedAt = now;
            var before = post.Status;
            // a new picture is a change like any other, but it can't fail the checks: its shape was checked above
            await changes.SaveAsync(post, before, changes.Changed(post, publishes, now), mustStayReady: false, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            // nothing points at what was just stored
            await SocialAssetService.DeleteObjectsAsync(store, [key], CancellationToken.None);
            throw;
        }

        if (replaced is not null)
        {
            await SocialAssetService.DeleteObjectsAsync(store, [replaced], cancellationToken);
        }
    }

    public async Task RemoveAsync(long postId, long mediaId, SocialShape shape, CancellationToken cancellationToken = default)
    {
        var publishes = (await views.AccessAsync(cancellationToken)).Publish;
        string? gone = null;
        await using (var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken))
        {
            var post = await changes.LockedAsync(postId, SocialPostAction.Change, cancellationToken);
            var media = PictureOf(post, mediaId);
            if (media.Renders.FirstOrDefault(r => r.Shape == shape) is { } render)
            {
                // the next time it is needed it is fitted automatically again
                gone = render.StorageKey;
                media.Renders.Remove(render);
                posts.Remove(render);
                var before = post.Status;
                await changes.SaveAsync(post, before, changes.Changed(post, publishes, clock.UtcNow), mustStayReady: false, cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        if (gone is not null)
        {
            await SocialAssetService.DeleteObjectsAsync(store, [gone], cancellationToken);
        }
    }

    /// <summary>A video isn't edited as a picture: it has its own cut.</summary>
    private static SocialPostMedia PictureOf(SocialPost post, long mediaId)
        => post.Media.SingleOrDefault(m => m.Id == mediaId) is { Asset.Kind: SocialAssetKind.Photo } media
            ? media
            : throw new NotFoundException(NoPicture);

    /// <summary>Reads what the editor sent, checks it is a picture of the shape, and makes it ready.</summary>
    private static async Task<(byte[] Jpeg, int Width, int Height)> ReadAsync(Stream picture, SocialShape shape, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await picture.CopyToAsync(buffer, cancellationToken);
        if (buffer.Length == 0 || buffer.Length > SocialPostRules.MaxEditedBytes)
        {
            throw Refused($"The edited picture can be at most {SocialPostRules.MaxEditedBytes / (1024 * 1024)} MB.");
        }

        var bytes = buffer.ToArray();
        using var codec = SKCodec.Create(new MemoryStream(bytes));
        if (codec is null || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png) || Pictures.IsTooLarge(bytes))
        {
            throw Refused("That isn't a picture the editor makes (a JPEG or PNG).");
        }

        if (SocialPostRules.CheckEdited(codec.Info.Width, codec.Info.Height, shape) is { } problem)
        {
            throw Refused(problem);
        }

        return SocialRenderer.Render(bytes, shape) ?? throw Refused("That picture couldn't be read.");
    }

    /// <summary>The editor's state as it sent it, once it is JSON of a sane size. An edit with none still counts as one.</summary>
    private static string StateOf(string? designState)
    {
        if (string.IsNullOrWhiteSpace(designState))
        {
            return "{}";
        }

        if (designState.Length > SocialPostRules.MaxDesignStateLength)
        {
            throw new RequestValidationException(ErrorCodes.ValidationFailed, "designState", "The editor's saved state is too large to keep.");
        }

        try
        {
            using var _ = JsonDocument.Parse(designState);
            return designState;
        }
        catch (JsonException)
        {
            throw new RequestValidationException(ErrorCodes.ValidationFailed, "designState", "The editor's saved state couldn't be read.");
        }
    }

    private static RequestValidationException Refused(string message) => new(ErrorCodes.ValidationFailed, "file", message);
}
