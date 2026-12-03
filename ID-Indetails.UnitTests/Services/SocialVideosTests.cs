using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Services.Social.Implementation;
using ID_Indetails.UnitTests.Proton;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shouldly;
using SkiaSharp;

namespace ID_Indetails.UnitTests.Services;

public class SocialVideosTests
{
    private static SocialVideos Videos(SocialMediaOptions? options = null)
        => new(Options.Create(options ?? new SocialMediaOptions()), NullLogger<SocialVideos>.Instance);

    private static byte[] Logo()
    {
        using var bitmap = new SKBitmap(400, 200);
        bitmap.Erase(new SKColor(200, 30, 30));
        using var png = bitmap.PeekPixels().Encode(SKEncodedImageFormat.Png, 100)!;
        return png.ToArray();
    }

    [Fact]
    public void A_title_is_drawn_only_in_letters_that_can_be_set_left_to_right()
    {
        SocialVideos.CanWrite("Villa Rizk, Beit Mery 2026").ShouldBeTrue();
        // Arabic and Hebrew would be set backwards and unjoined, so they are refused rather than drawn wrong
        SocialVideos.CanWrite("فيلا رزق").ShouldBeFalse();
        SocialVideos.CanWrite("וילה").ShouldBeFalse();
    }

    [Fact]
    public void The_title_and_the_logo_are_see_through_pictures_the_size_of_the_frame()
    {
        using var title = SKBitmap.Decode(SocialVideos.TitlePicture("A long title that has to be broken over more than one line"));
        (title.Width, title.Height).ShouldBe((SocialVideoRules.Width, SocialVideoRules.Height));
        title.GetPixel(10, 10).Alpha.ShouldBe((byte)0);
        // the band behind the words sits in the lower part, clear of what the apps draw at the bottom
        title.GetPixel(540, 1400).Alpha.ShouldBeGreaterThan((byte)0);

        using var logo = SKBitmap.Decode(SocialVideos.LogoPicture(Logo())!);
        (logo.Width, logo.Height).ShouldBe((SocialVideoRules.Width, SocialVideoRules.Height));
        logo.GetPixel(10, 10).Alpha.ShouldBe((byte)0);
        logo.GetPixel(900, 300).ShouldBe(new SKColor(200, 30, 30));
        SocialVideos.LogoPicture([1, 2, 3]).ShouldBeNull();
    }

    [Fact]
    public async Task A_server_without_ffmpeg_takes_no_videos_and_fails_quietly_when_asked()
    {
        Videos(new SocialMediaOptions { FfmpegPath = "" }).IsAvailable.ShouldBeFalse();
        var missing = Videos(new SocialMediaOptions { FfmpegPath = "no-such-ffmpeg", FfprobePath = "no-such-ffprobe" });

        missing.NotInstalled.ShouldBeFalse();
        (await missing.ProbeAsync("nothing.mp4", CancellationToken.None)).ShouldBeNull();
        // so a video that fails here is told apart from one that can't be read
        missing.NotInstalled.ShouldBeTrue();
        (await missing.WorkingCopyAsync("nothing.mp4", "out.mp4", new VideoFacts(1080, 1920, 5, 30, true), CancellationToken.None)).ShouldBeFalse();
    }

    /// <summary>The whole way with the real ffmpeg: read, working copy, poster, and a cut with its title and logo. Skipped without ffmpeg.</summary>
    [FfmpegFact]
    public async Task A_video_is_read_copied_and_cut()
    {
        var videos = Videos();
        var folder = Directory.CreateTempSubdirectory("social-test-video-");
        try
        {
            var original = Path.Combine(folder.FullName, "clip.mp4");
            var made = System.Diagnostics.Process.Start("ffmpeg",
            [
                "-hide_banner", "-loglevel", "error", "-f", "lavfi", "-i", "testsrc=duration=6:size=1280x720:rate=30",
                "-f", "lavfi", "-i", "sine=frequency=440:duration=6", "-pix_fmt", "yuv420p", "-c:a", "aac", "-shortest", original,
            ])!;
            await made.WaitForExitAsync();

            var video = (await videos.ProbeAsync(original, CancellationToken.None)).ShouldNotBeNull();
            (video.Width, video.Height, video.HasSound).ShouldBe((1280, 720, true));
            video.Seconds.ShouldBe(6, 0.3);

            var working = Path.Combine(folder.FullName, "working.mp4");
            (await videos.WorkingCopyAsync(original, working, video, CancellationToken.None)).ShouldBeTrue();
            var copy = (await videos.ProbeAsync(working, CancellationToken.None)).ShouldNotBeNull();
            (copy.Width, copy.Height, copy.HasSound).ShouldBe((1280, 720, true));

            var poster = (await videos.PosterAsync(working, folder.FullName, 1, CancellationToken.None)).ShouldNotBeNull();
            using (var picture = SKBitmap.Decode(poster))
            {
                (picture.Width, picture.Height).ShouldBe((1280, 720));
            }

            var filled = Path.Combine(folder.FullName, "filled.mp4");
            var cut = new VideoCut(1, 5, Fill: true, Title: "Villa Rizk", Logo: true);
            (await videos.RenderAsync(working, filled, folder.FullName, cut, copy.Seconds, Logo(), CancellationToken.None)).ShouldBeTrue();
            var reel = (await videos.ProbeAsync(filled, CancellationToken.None)).ShouldNotBeNull();
            (reel.Width, reel.Height, reel.HasSound).ShouldBe((SocialVideoRules.Width, SocialVideoRules.Height, true));
            reel.Seconds.ShouldBe(4, 0.3);

            var fitted = Path.Combine(folder.FullName, "fitted.mp4");
            (await videos.RenderAsync(working, fitted, folder.FullName, new VideoCut(), copy.Seconds, null, CancellationToken.None)).ShouldBeTrue();
            var whole = (await videos.ProbeAsync(fitted, CancellationToken.None)).ShouldNotBeNull();
            (whole.Width, whole.Height).ShouldBe((SocialVideoRules.Width, SocialVideoRules.Height));
            whole.Seconds.ShouldBe(6, 0.3);

            // what isn't a video is refused, not guessed at
            var text = Path.Combine(folder.FullName, "notes.mp4");
            await File.WriteAllTextAsync(text, "This is not a video.");
            (await videos.ProbeAsync(text, CancellationToken.None)).ShouldBeNull();
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
