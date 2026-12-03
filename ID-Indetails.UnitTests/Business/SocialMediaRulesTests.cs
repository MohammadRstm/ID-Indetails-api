using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Services.Social.Implementation;
using Shouldly;
using SkiaSharp;

namespace ID_Indetails.UnitTests.Business;

public class SocialMediaRulesTests
{
    private static byte[] Picture(int width, int height, SKEncodedImageFormat format, bool transparent = false)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(transparent ? SKColors.Transparent : new SKColor(200, 190, 170));
            using var wall = new SKPaint { Color = new SKColor(60, 90, 120) };
            canvas.DrawRect(width / 4f, height / 4f, width / 2f, height / 2f, wall);
        }

        using var encoded = bitmap.PeekPixels().Encode(format, 90)!;
        return encoded.ToArray();
    }

    private static (int Width, int Height, SKEncodedImageFormat Format) Read(byte[] picture)
    {
        using var codec = SKCodec.Create(new MemoryStream(picture))!;
        return (codec.Info.Width, codec.Info.Height, codec.EncodedFormat);
    }

    [Theory]
    [InlineData("villa.jpg")]
    [InlineData("Villa Rizk.JPEG")]
    [InlineData("plan.png")]
    [InlineData("render.webp")]
    public void The_library_takes_pictures(string name)
        => SocialMediaRules.CheckUpload(name, 5_000_000).ShouldBeNull();

    [Theory]
    [InlineData("photo.heic")]
    [InlineData("walkthrough.mp4")]
    [InlineData("presentation.pdf")]
    [InlineData("logo.svg")]
    [InlineData("noextension")]
    public void Anything_else_is_refused_by_its_name(string name)
    {
        var denial = SocialMediaRules.CheckUpload(name, 5_000_000)!;

        denial.Code.ShouldBe(ErrorCodes.SocialFileTypeNotAllowed);
        denial.Field.ShouldBe("fileName");
    }

    [Fact]
    public void A_picture_over_64_mb_is_too_large()
    {
        SocialMediaRules.CheckUpload("villa.jpg", SocialMediaRules.MaxPhotoBytes).ShouldBeNull();
        SocialMediaRules.CheckUpload("villa.jpg", SocialMediaRules.MaxPhotoBytes + 1)!.Code.ShouldBe(ErrorCodes.SocialFileTooLarge);
    }

    [Fact]
    public void An_item_is_named_after_its_file_and_its_keys_never_are()
    {
        SocialMediaRules.NameOf("Villa Rizk - pool.jpg").ShouldBe("Villa Rizk - pool");
        SocialMediaRules.NameOf(new string('a', 300) + ".jpg").Length.ShouldBe(SocialMediaRules.MaxNameLength);
        SocialMediaRules.NewOriginalKey().ShouldStartWith("social/originals/");
        SocialMediaRules.NewOriginalKey().ShouldNotBe(SocialMediaRules.NewOriginalKey());
        SocialMediaRules.WorkingKey(7, "jpg").ShouldBe("social/assets/7/working.jpg");
        SocialMediaRules.ThumbKey(7).ShouldBe("social/assets/7/thumb.webp");
    }

    [Fact]
    public void Media_leaves_storage_after_the_days_it_is_kept_counted_from_its_last_post()
    {
        var added = new DateOnly(2026, 12, 3);

        SocialMediaRules.DeletesOn(added, null, 90).ShouldBe(new DateOnly(2027, 3, 3));
        SocialMediaRules.DeletesOn(added, new DateOnly(2027, 1, 10), 90).ShouldBe(new DateOnly(2027, 4, 10));
    }

    [Fact]
    public void A_large_photo_gets_a_working_copy_of_4096_pixels_and_a_small_thumbnail()
    {
        var copies = SocialPictures.Copies(Picture(6000, 4000, SKEncodedImageFormat.Jpeg))!;

        (copies.Width, copies.Height).ShouldBe((6000, 4000));
        copies.WorkingContentType.ShouldBe("image/jpeg");
        Read(copies.Working).ShouldBe((4096, 2731, SKEncodedImageFormat.Jpeg));
        Read(copies.Thumbnail).ShouldBe((480, 320, SKEncodedImageFormat.Webp));
    }

    [Fact]
    public void A_small_picture_keeps_its_size()
    {
        var copies = SocialPictures.Copies(Picture(800, 1000, SKEncodedImageFormat.Png))!;

        (copies.Width, copies.Height).ShouldBe((800, 1000));
        Read(copies.Working).ShouldBe((800, 1000, SKEncodedImageFormat.Jpeg));
        Read(copies.Thumbnail).ShouldBe((384, 480, SKEncodedImageFormat.Webp));
    }

    [Fact]
    public void A_picture_with_transparency_keeps_it_in_a_png_working_copy()
    {
        var copies = SocialPictures.Copies(Picture(600, 300, SKEncodedImageFormat.Png, transparent: true))!;

        copies.WorkingContentType.ShouldBe("image/png");
        copies.WorkingExtension.ShouldBe("png");
        using var working = SKBitmap.Decode(copies.Working);
        working.GetPixel(2, 2).Alpha.ShouldBe((byte)0);
    }

    [Fact]
    public void What_is_not_a_picture_gives_no_copies()
    {
        SocialPictures.Copies([0xFF, 0xD8, 0xFF, 0xE0, .. new byte[200]]).ShouldBeNull();
        SocialPictures.Copies("not a picture"u8.ToArray()).ShouldBeNull();
    }
}
