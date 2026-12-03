using ID_Indetails.api.Services.Files.Implementation;
using SkiaSharp;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>What the library keeps of a picture beside its original.</summary>
/// <param name="Width">The original's width in pixels, upright.</param>
/// <param name="WorkingContentType">JPEG, or PNG when the picture has transparency (a logo).</param>
public sealed record PictureCopies(int Width, int Height, byte[] Working, string WorkingContentType, string WorkingExtension, byte[] Thumbnail);

/// <summary>
/// Makes a library picture's working copy and thumbnail (SkiaSharp). Both are upright, in sRGB, and carry nothing of
/// the camera's data (the place a photo was taken, the device), because a working copy is what ends up posted.
/// </summary>
public static class SocialPictures
{
    /// <summary>The working copy's longest side: enough for any platform's shape, and a size every phone's browser can edit.</summary>
    public const int WorkingEdge = 4096;

    public const int ThumbEdge = 480;

    private const int WorkingQuality = 90;
    private const int ThumbQuality = 75;

    /// <summary>
    /// The most pixels an original may declare: a 100-megapixel camera's. A JPEG that large is read at a fraction of
    /// its size, so no more than <see cref="Pictures.MaxPixels"/> are ever held in memory.
    /// </summary>
    public const long MaxPixels = 110_000_000;

    /// <summary>The copies, or null when the picture can't be read or would take too much memory to read.</summary>
    public static PictureCopies? Copies(byte[] photo)
    {
        using var codec = SKCodec.Create(new MemoryStream(photo));
        if (codec is null || (long)codec.Info.Width * codec.Info.Height > MaxPixels)
        {
            return null;
        }

        // a JPEG can be read at eighths of its size: the smallest that still covers the working copy
        var longest = Math.Max(codec.Info.Width, codec.Info.Height);
        var eighths = MathF.Ceiling(Math.Min(1f, (float)WorkingEdge / longest) * 8) / 8;
        var size = codec.GetScaledDimensions(eighths);
        if ((long)size.Width * size.Height > Pictures.MaxPixels)
        {
            return null;
        }

        var info = new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb());
        using var decoded = new SKBitmap(info);
        if (codec.GetPixels(info, decoded.GetPixels()) is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
        {
            return null;
        }

        // many PNGs carry a transparency channel with nothing transparent in it: only a real see-through pixel counts
        var transparent = codec.Info.AlphaType != SKAlphaType.Opaque && HasSeeThroughPixel(decoded);

        using var turned = Pictures.Upright(decoded, codec.EncodedOrigin);
        var upright = turned ?? decoded;
        var sideways = upright.Width != decoded.Width;
        var width = sideways ? codec.Info.Height : codec.Info.Width;
        var height = sideways ? codec.Info.Width : codec.Info.Height;

        using var working = Fit(upright, WorkingEdge);
        using var thumb = Fit(working ?? upright, ThumbEdge);
        var workingBytes = Encode(working ?? upright, transparent ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg, WorkingQuality);
        var thumbBytes = Encode(thumb ?? working ?? upright, SKEncodedImageFormat.Webp, ThumbQuality);
        return workingBytes is null || thumbBytes is null
            ? null
            : new PictureCopies(width, height, workingBytes, transparent ? "image/png" : "image/jpeg", transparent ? "png" : "jpg", thumbBytes);
    }

    private static bool HasSeeThroughPixel(SKBitmap picture)
    {
        var bytes = picture.GetPixelSpan();
        for (var alpha = 3; alpha < bytes.Length; alpha += 4)
        {
            if (bytes[alpha] != byte.MaxValue)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The picture with its longest side at most <paramref name="edge"/>; null when it already is.</summary>
    private static SKBitmap? Fit(SKBitmap picture, int edge)
    {
        var longest = Math.Max(picture.Width, picture.Height);
        if (longest <= edge)
        {
            return null;
        }

        var size = new SKSizeI(Scaled(picture.Width, edge, longest), Scaled(picture.Height, edge, longest));
        return picture.Resize(size, new SKSamplingOptions(SKCubicResampler.Mitchell));
    }

    private static int Scaled(int side, int edge, int longest) => Math.Max(1, (int)Math.Round(side * (double)edge / longest));

    private static byte[]? Encode(SKBitmap picture, SKEncodedImageFormat format, int quality)
    {
        using var pixels = picture.PeekPixels();
        using var data = pixels.Encode(format, quality);
        return data?.ToArray();
    }
}
