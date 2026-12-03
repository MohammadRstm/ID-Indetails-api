using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Enums;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class SocialVideoRulesTests
{
    private static PostTargetFacts Target(SocialPlatform platform, SocialPlacement placement, string caption = "A walk through the villa.")
        => new(platform, placement, platform == SocialPlatform.Instagram ? "@idindetails" : "ID InDetails", SocialAccountStatus.Ok, caption);

    private static PostMediaFacts Video(double seconds = 30, bool failed = false)
        => new("Walkthrough", SocialAssetStatus.Ready, true, 1080, 1920, false, SocialAssetKind.Video, seconds, failed);

    private static PostMediaFacts Picture() => new("Pool", SocialAssetStatus.Ready, true, 3000, 2000, true);

    private static PostChecks Check(IReadOnlyList<PostTargetFacts> targets, IReadOnlyList<PostMediaFacts> media)
        => SocialPostRules.Check(targets, media, instagramPictures: 10, facebookReelSeconds: 90);

    [Theory]
    [InlineData(3840, 2160, 1920, 1080)]
    [InlineData(2160, 3840, 1080, 1920)]
    [InlineData(1080, 1920, 1080, 1920)]
    [InlineData(1281, 721, 1280, 720)]
    [InlineData(640, 361, 640, 360)]
    public void The_working_copy_is_no_larger_than_full_hd_and_has_even_sides(int width, int height, int workingWidth, int workingHeight)
        => SocialVideoRules.WorkingSize(width, height).ShouldBe((workingWidth, workingHeight));

    [Theory]
    [InlineData(23.976, true)]
    [InlineData(29.97, true)]
    [InlineData(60d, true)]
    [InlineData(15d, false)]
    [InlineData(120d, false)]
    [InlineData(null, false)]
    public void A_rate_the_platforms_take_is_kept_and_any_other_becomes_30(double? rate, bool kept)
        => SocialVideoRules.KeepsRate(rate).ShouldBe(kept);

    [Fact]
    public void Only_a_9_16_video_goes_out_as_it_is()
    {
        SocialVideoRules.NeedsFitting(1080, 1920).ShouldBeFalse();
        SocialVideoRules.NeedsFitting(720, 1280).ShouldBeFalse();
        // a pixel or two off is still 9:16
        SocialVideoRules.NeedsFitting(1080, 1918).ShouldBeFalse();
        SocialVideoRules.NeedsFitting(1920, 1080).ShouldBeTrue();
        SocialVideoRules.NeedsFitting(1080, 1350).ShouldBeTrue();
    }

    [Fact]
    public void A_cut_plays_from_its_start_to_its_end_or_the_video_s()
    {
        SocialVideoRules.LengthOf(null, 42.5).ShouldBe(42.5);
        SocialVideoRules.LengthOf(new VideoCut(5, 20), 42).ShouldBe(15);
        SocialVideoRules.LengthOf(new VideoCut(5), 42).ShouldBe(37);
        SocialVideoRules.LengthOf(new VideoCut(0, 60), 42).ShouldBe(42);
    }

    [Fact]
    public void A_cut_that_keeps_the_whole_video_and_adds_nothing_changes_nothing()
    {
        SocialVideoRules.IsPlain(new VideoCut(), 42).ShouldBeTrue();
        SocialVideoRules.IsPlain(new VideoCut(0, 42, Fill: true), 42).ShouldBeTrue();
        SocialVideoRules.IsPlain(new VideoCut(1), 42).ShouldBeFalse();
        SocialVideoRules.IsPlain(new VideoCut(0, 30), 42).ShouldBeFalse();
        SocialVideoRules.IsPlain(new VideoCut(CoverAt: 3), 42).ShouldBeFalse();
        SocialVideoRules.IsPlain(new VideoCut(Title: "Villa Rizk"), 42).ShouldBeFalse();
        SocialVideoRules.IsPlain(new VideoCut(Logo: true), 42).ShouldBeFalse();
    }

    [Fact]
    public void A_cut_has_to_fit_the_video_and_last_three_seconds()
    {
        SocialVideoRules.CheckCut(new VideoCut(5, 20, true, 2, "Villa Rizk", true), 42, hasLogo: true).ShouldBeNull();
        SocialVideoRules.CheckCut(new VideoCut(), 3, hasLogo: false).ShouldBeNull();

        SocialVideoRules.CheckCut(new VideoCut(41), 42, false)!.Field.ShouldBe("start");
        var beyond = SocialVideoRules.CheckCut(new VideoCut(0, 50), 42, false)!;
        (beyond.Field, beyond.Message).ShouldBe(("end", "The video is only 0:42 long."));
        var brief = SocialVideoRules.CheckCut(new VideoCut(10, 12), 42, false)!;
        (brief.Field, brief.Message).ShouldBe(("end", "A cut has to be at least 3 seconds long."));
        SocialVideoRules.CheckCut(new VideoCut(0, 10, CoverAt: 11), 42, false)!.Field.ShouldBe("coverAt");
        SocialVideoRules.CheckCut(new VideoCut(Logo: true), 42, hasLogo: false)!.Field.ShouldBe("logo");
    }

    [Fact]
    public void A_cut_is_kept_as_json_and_read_back()
    {
        var cut = new VideoCut(1.5, 12, true, 2, "Villa Rizk", true);

        SocialVideoRules.Read(SocialVideoRules.Write(cut)).ShouldBe(cut);
        SocialVideoRules.Write(cut).ShouldContain("\"coverAt\":2");
        SocialVideoRules.Read(null).ShouldBeNull();
        SocialVideoRules.Read("not json").ShouldBeNull();
    }

    [Theory]
    [InlineData(42, "0:42")]
    [InlineData(59.6, "1:00")]
    [InlineData(725, "12:05")]
    public void A_length_reads_as_minutes_and_seconds(double seconds, string clock)
        => SocialVideoRules.Clock(seconds).ShouldBe(clock);

    [Fact]
    public void What_ffprobe_says_is_read_upright()
    {
        const string phone = """
            {"streams":[
              {"codec_type":"video","width":1920,"height":1080,"avg_frame_rate":"30000/1001","side_data_list":[{"side_data_type":"Display Matrix","rotation":-90}]},
              {"codec_type":"audio","avg_frame_rate":"0/0"}],
             "format":{"duration":"12.480000"}}
            """;

        var video = SocialVideoRules.ReadProbe(phone)!;

        // filmed upright: the phone stores it on its side and says how far to turn it
        (video.Width, video.Height, video.Seconds, video.HasSound).ShouldBe((1080, 1920, 12.48, true));
        video.FrameRate!.Value.ShouldBe(29.97, 0.001);

        var older = SocialVideoRules.ReadProbe("""{"streams":[{"codec_type":"video","width":1280,"height":720,"avg_frame_rate":"25/1","tags":{"rotate":"90"}}],"format":{"duration":"4"}}""")!;
        (older.Width, older.Height, older.HasSound, older.FrameRate).ShouldBe((720, 1280, false, 25d));
    }

    [Theory]
    [InlineData("""{"streams":[{"codec_type":"audio"}],"format":{"duration":"4"}}""")]
    [InlineData("""{"streams":[{"codec_type":"video","width":1280,"height":720}],"format":{}}""")]
    [InlineData("""{"streams":[{"codec_type":"video","width":0,"height":720}],"format":{"duration":"4"}}""")]
    [InlineData("not json")]
    public void What_names_no_video_or_no_length_isn_t_one(string probe)
        => SocialVideoRules.ReadProbe(probe).ShouldBeNull();

    [Fact]
    public void A_video_is_read_as_a_local_mp4_whatever_it_claims()
    {
        var arguments = SocialVideoRules.ProbeArguments("/tmp/in");

        arguments.ShouldContain("file");
        arguments[^1].ShouldBe("/tmp/in");
        string.Join(' ', arguments).ShouldContain("-protocol_whitelist file -f mov");
    }

    [Fact]
    public void A_working_copy_is_an_mp4_both_platforms_take_with_nothing_of_the_phone_s_data()
    {
        var line = string.Join(' ', SocialVideoRules.WorkingArguments("/tmp/in", "/tmp/out.mp4", new VideoFacts(3840, 2160, 20, 30, true)));

        line.ShouldContain("-protocol_whitelist file -f mov -i /tmp/in");
        line.ShouldContain("-vf scale=1920:1080,setsar=1 ");
        line.ShouldContain("-map_metadata -1");
        line.ShouldContain("-c:v libx264");
        line.ShouldContain("-pix_fmt yuv420p");
        line.ShouldContain("-c:a aac");
        line.ShouldContain("-movflags +faststart");
        line.ShouldEndWith("/tmp/out.mp4");

        // slow motion, or a screen recording's few pictures a second, is made 30
        string.Join(' ', SocialVideoRules.WorkingArguments("/tmp/in", "/tmp/out.mp4", new VideoFacts(1080, 1920, 20, 240, false)))
            .ShouldContain("-vf scale=1080:1920,setsar=1,fps=30 ");
    }

    [Fact]
    public void A_cut_is_trimmed_fitted_to_9_16_and_carries_its_title_and_logo_as_pictures()
    {
        var cut = new VideoCut(2.5, 14, Fill: false, Title: "Villa Rizk'; rm -rf /", Logo: true);

        var arguments = SocialVideoRules.RenderArguments("/tmp/in.mp4", "/tmp/out.mp4", cut, 42, "/tmp/title.png", "/tmp/logo.png");
        var line = string.Join(' ', arguments);

        line.ShouldContain("-ss 2.5 -t 11.5 -protocol_whitelist file -f mov -i /tmp/in.mp4");
        line.ShouldContain("[0:v]scale=1080:1920:force_original_aspect_ratio=decrease,pad=1080:1920:(ow-iw)/2:(oh-ih)/2:color=black,setsar=1[v0]");
        line.ShouldContain("[v0][1:v]overlay=0:0:enable='between(t,0,4)'[v1]");
        line.ShouldContain("[v1][2:v]overlay=0:0[v2]");
        line.ShouldContain("-map [v2] -map 0:a:0?");
        // the title's words never reach ffmpeg: only the picture drawn from them does
        arguments.ShouldNotContain(a => a.Contains("Villa") || a.Contains("rm -rf"));
    }

    [Fact]
    public void A_cut_that_fills_the_frame_is_cropped_and_one_with_nothing_over_it_has_no_layers()
    {
        var line = string.Join(' ', SocialVideoRules.RenderArguments("/tmp/in.mp4", "/tmp/out.mp4", new VideoCut(Fill: true), 20, null, null));

        line.ShouldContain("[0:v]scale=1080:1920:force_original_aspect_ratio=increase,crop=1080:1920,setsar=1[v0]");
        line.ShouldContain("-ss 0 -t 20 ");
        line.ShouldContain("-map [v0]");
        line.ShouldNotContain("overlay");
    }

    [Fact]
    public void A_reel_is_one_video_on_either_platform()
    {
        SocialPostRules.PlacementsOf(SocialPlatform.Facebook).ShouldContain(SocialPlacement.Reel);
        SocialPostRules.PlacementsOf(SocialPlatform.Instagram).ShouldContain(SocialPlacement.Reel);

        Check([Target(SocialPlatform.Instagram, SocialPlacement.Reel), Target(SocialPlatform.Facebook, SocialPlacement.Reel)], [Video()]).Problems.ShouldBeEmpty();
        Check([Target(SocialPlatform.Instagram, SocialPlacement.Reel)], [Picture()]).Problems.ShouldBe(["Instagram reel takes exactly one video."]);
        Check([Target(SocialPlatform.Facebook, SocialPlacement.Reel)], []).Problems.ShouldBe(["Facebook reel takes exactly one video."]);
    }

    [Fact]
    public void A_video_goes_out_on_its_own_and_never_as_a_feed_post()
    {
        Check([Target(SocialPlatform.Instagram, SocialPlacement.Reel)], [Video(), Picture()]).Problems.ShouldBe(
        [
            "A video goes out on its own: take the pictures out of the post, or the video.",
            "Instagram reel takes exactly one video.",
        ]);
        Check([Target(SocialPlatform.Facebook, SocialPlacement.Feed), Target(SocialPlatform.Instagram, SocialPlacement.Feed)], [Video()]).Problems.ShouldBe(
        [
            "Facebook post: a video goes out as a reel or a story.",
            "Instagram post: a video goes out as a reel or a story.",
        ]);
    }

    [Fact]
    public void Each_place_takes_a_video_only_so_long()
    {
        Check([Target(SocialPlatform.Instagram, SocialPlacement.Reel), Target(SocialPlatform.Facebook, SocialPlacement.Reel)], [Video(120)]).Problems
            .ShouldBe(["Facebook reel: the video is 2:00 long, and at most 1:30 is taken. Cut it shorter."]);
        Check([Target(SocialPlatform.Instagram, SocialPlacement.Story), Target(SocialPlatform.Facebook, SocialPlacement.Story)], [Video(75)]).Problems.ShouldBe(
        [
            "Instagram story: the video is 1:15 long, and at most 1:00 is taken. Cut it shorter.",
            "Facebook story: the video is 1:15 long, and at most 1:00 is taken. Cut it shorter.",
        ]);
        Check([Target(SocialPlatform.Instagram, SocialPlacement.Reel)], [Video(2)]).Problems.ShouldBe(["Instagram reel: the video is shorter than 3 seconds."]);
        Check([Target(SocialPlatform.Instagram, SocialPlacement.Reel)], [Video(900)]).Problems.ShouldBeEmpty();
        Check([Target(SocialPlatform.Instagram, SocialPlacement.Story)], [Video(30)]).Problems.ShouldBeEmpty();
    }

    [Fact]
    public void A_reel_s_caption_is_checked_like_a_post_s()
    {
        var tags = string.Join(' ', Enumerable.Range(1, 31).Select(i => $"#tag{i}"));

        Check([Target(SocialPlatform.Instagram, SocialPlacement.Reel, tags)], [Video()]).Problems
            .ShouldBe(["Instagram reel: the caption has 31 hashtags; Instagram takes 30."]);
    }

    [Fact]
    public void A_video_whose_file_couldn_t_be_made_stops_the_post_and_a_video_needs_no_description()
    {
        var checks = Check([Target(SocialPlatform.Instagram, SocialPlacement.Reel)], [Video(failed: true)]);

        checks.Problems.ShouldBe(["Walkthrough couldn't be made ready for a reel or a story. Open its cut and save it again, or take the video out of the post."]);
        checks.Warnings.ShouldBeEmpty();
    }
}
