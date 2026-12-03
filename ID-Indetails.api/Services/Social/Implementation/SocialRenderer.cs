using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.ContentStore.Abstraction;
using SkiaSharp;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// Makes a post picture ready for a shape: the working copy cropped as <see cref="SocialPostRules.Fit"/> says, on a
/// white ground (a JPEG has no transparency), saved as a JPEG small enough for Instagram, in the content store. A
/// picture someone edited already has its file and is left alone.
/// </summary>
public sealed class SocialRenderer(IContentStore store, IClock clock)
{
    public const string ContentType = "image/jpeg";

    private static readonly int[] Qualities = [90, 82, 74, 66];

    /// <summary>The picture's ready file for the shape, made now when there is none. Null when its working copy is gone or can't be read.</summary>
    public async Task<SocialRender?> EnsureAsync(SocialPostMedia media, SocialShape shape, CancellationToken cancellationToken)
    {
        if (media.Renders.FirstOrDefault(r => r.Shape == shape) is { } ready)
        {
            return ready;
        }

        using var working = new MemoryStream();
        if (media.Asset.WorkingKey is null || !await store.DownloadAsync(media.Asset.WorkingKey, working, cancellationToken))
        {
            return null;
        }

        var made = Render(working.ToArray(), shape);
        if (made is null)
        {
            return null;
        }

        var render = new SocialRender
        {
            Shape = shape,
            StorageKey = NewKey(),
            Width = made.Value.Width,
            Height = made.Value.Height,
            SizeBytes = made.Value.Jpeg.Length,
            CreatedAt = clock.UtcNow,
        };
        await store.PutAsync(render.StorageKey, new MemoryStream(made.Value.Jpeg), ContentType, cancellationToken);
        media.Renders.Add(render);
        return render;
    }

    /// <summary>Where a new ready file goes in the content store.</summary>
    public static string NewKey() => $"{SocialMediaRules.KeyPrefix}renders/{Guid.NewGuid():N}.jpg";

    /// <summary>The fitted JPEG and its size; null when the picture can't be read.</summary>
    public static (byte[] Jpeg, int Width, int Height)? Render(byte[] workingCopy, SocialShape shape)
    {
        using var picture = SKBitmap.Decode(workingCopy);
        if (picture is null)
        {
            return null;
        }

        var fit = SocialPostRules.Fit(picture.Width, picture.Height, shape);
        using var ready = new SKBitmap(new SKImageInfo(fit.Width, fit.Height, SKColorType.Rgba8888, SKAlphaType.Opaque, SKColorSpace.CreateSrgb()));
        using (var canvas = new SKCanvas(ready))
        {
            canvas.Clear(SKColors.White);
            using var image = SKImage.FromBitmap(picture);
            canvas.DrawImage(
                image,
                new SKRect(fit.X, fit.Y, fit.X + fit.CropWidth, fit.Y + fit.CropHeight),
                new SKRect(0, 0, fit.Width, fit.Height),
                new SKSamplingOptions(SKCubicResampler.Mitchell));
        }

        using var pixels = ready.PeekPixels();
        foreach (var quality in Qualities)
        {
            using var jpeg = pixels.Encode(SKEncodedImageFormat.Jpeg, quality);
            if (jpeg is not null && (jpeg.Size <= SocialPostRules.MaxPictureBytes || quality == Qualities[^1]))
            {
                return (jpeg.ToArray(), fit.Width, fit.Height);
            }
        }

        return null;
    }
}
