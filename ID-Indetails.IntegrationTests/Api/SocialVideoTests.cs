using System.Text;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Services.ContentStore.Abstraction;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// Video in social media (docs/social-media.md, "Video"): a video in a post, its cut, and its way out as a reel or a
/// story. Most tests put a video in the library as the worker leaves one, so they run without ffmpeg; the last goes
/// the whole way with the real ffmpeg and is skipped where it isn't installed.
/// </summary>
public class SocialVideoTests : IClassFixture<SocialPublishingApiFactory>
{
    private const string Posts = "/api/social/posts";
    private const string Assets = "/api/social/assets";
    private const string Caption = "A walk through the villa. #architecture";
    private const string Waiting = "The video is being made ready.";

    private readonly SocialPublishingApiFactory _api;
    private readonly AuthTestSteps _steps;
    private readonly SocialTestSteps _social;

    public SocialVideoTests(SocialPublishingApiFactory api)
    {
        _api = api;
        _steps = new AuthTestSteps(api);
        _social = new SocialTestSteps(api, _steps);
        ((MemoryCache)api.Services.GetRequiredService<IMemoryCache>()).Clear();
        api.Meta.Reset();
    }

    private HttpClient Client => _steps.Client;

    private FakeMeta Meta => _api.Meta;

    private sealed record Setup(AuthResponse SuperAdmin, AuthResponse Staff, long Facebook, long Instagram);

    private async Task<Setup> ReadyAsync()
    {
        var (superAdmin, staff) = await _social.PeopleAsync();
        var connection = await (await Client.PostEmptyAsync("/api/social/connection/check", superAdmin.AccessToken)).ReadAsync<SocialConnectionResponse>();
        return new Setup(
            superAdmin, staff,
            connection.Accounts.Single(a => a is { Platform: SocialPlatform.Facebook, Status: SocialAccountStatus.Ok }).Id,
            connection.Accounts.Single(a => a is { Platform: SocialPlatform.Instagram, Status: SocialAccountStatus.Ok }).Id);
    }

    /// <summary>A video in the library as the worker leaves one: its row, and a few bytes where its working copy would be.</summary>
    private async Task<long> VideoAsync(AuthResponse who, int width = 1080, int height = 1920, double seconds = 20)
    {
        await using var db = _api.Database.CreateContext();
        var asset = new SocialAsset
        {
            Kind = SocialAssetKind.Video,
            Status = SocialAssetStatus.Ready,
            Source = SocialAssetSource.Upload,
            Name = "Walkthrough",
            ContentType = "video/mp4",
            OriginalBytes = 64,
            StoredBytes = 64,
            Width = width,
            Height = height,
            DurationMs = (int)(seconds * 1000),
            WorkingContentType = SocialMediaRules.VideoContentType,
            UploadedById = who.User.Id,
            CreatedAt = DateTime.UtcNow,
        };
        db.SocialAssets.Add(asset);
        await db.SaveChangesAsync();
        asset.WorkingKey = SocialMediaRules.WorkingKey(asset.Id, "mp4");
        await db.SaveChangesAsync();
        await PutAsync(asset.WorkingKey, "Not really a video.");
        return asset.Id;
    }

    private async Task PutAsync(string key, string content)
    {
        await using var scope = _api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IContentStore>()
            .PutAsync(key, new MemoryStream(Encoding.UTF8.GetBytes(content)), SocialMediaRules.VideoContentType);
    }

    /// <summary>What the worker does when ffmpeg has made a cut's file: stores it under the row's key and says how large it is.</summary>
    private async Task MadeAsync(long mediaId)
    {
        await using var db = _api.Database.CreateContext();
        var render = await db.SocialRenders.SingleAsync(r => r.PostMediaId == mediaId && r.Shape == SocialShape.Vertical);
        await PutAsync(render.StorageKey, "The cut.");
        render.SizeBytes = 8;
        await db.SaveChangesAsync();
    }

    private async Task ItsTimeAsync(long postId)
    {
        await using var db = _api.Database.CreateContext();
        await db.SocialPostTargets.Where(t => t.PostId == postId)
            .ExecuteUpdateAsync(set => set.SetProperty(t => t.NextAttemptAt, DateTime.UtcNow.AddSeconds(-1)));
    }

    private static object Body(string caption, IEnumerable<long> media, params (long Account, string Placement)[] targets)
        => new
        {
            caption,
            media = media.Select(id => new { assetId = id }).ToArray(),
            targets = targets.Select(t => new { accountId = t.Account, placement = t.Placement }).ToArray(),
        };

    private async Task<SocialPostResponse> CreateAsync(AuthResponse who, object body)
    {
        var response = await Client.PostJsonAsync(Posts, body, who.AccessToken);
        ((int)response.StatusCode).ShouldBe(201, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<SocialPostResponse>();
    }

    private async Task<SocialPostResponse> GetAsync(AuthResponse who, long id)
        => await (await Client.GetAsync($"{Posts}/{id}", who.AccessToken)).ReadAsync<SocialPostResponse>();

    private async Task SendNowAsync(AuthResponse who, long id)
    {
        var response = await Client.PostEmptyAsync($"{Posts}/{id}/publish", who.AccessToken);
        ((int)response.StatusCode).ShouldBe(200, await response.Content.ReadAsStringAsync());
    }

    private async Task<SocialPostResponse> CutAsync(AuthResponse who, SocialPostResponse post, object cut)
    {
        var response = await Client.PutJsonAsync($"{Posts}/{post.Id}/media/{post.Media[0].Id}/video", cut, who.AccessToken);
        ((int)response.StatusCode).ShouldBe(200, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<SocialPostResponse>();
    }

    private static SocialPostTargetResponse Target(SocialPostResponse post, SocialPlatform platform) => post.Targets.Single(t => t.Platform == platform);

    [Fact]
    public async Task A_9_16_video_goes_out_as_a_reel_on_both_platforms_as_the_library_keeps_it()
    {
        var s = await ReadyAsync();
        var video = await VideoAsync(s.Staff);

        var draft = await CreateAsync(s.Staff, Body(Caption, [video], (s.Facebook, "reel"), (s.Instagram, "reel")));

        draft.Problems.ShouldBeEmpty();
        // a video carries no description for people who can't see it: neither platform takes one
        draft.Warnings.ShouldBeEmpty();
        var media = draft.Media.ShouldHaveSingleItem();
        (media.Kind, media.DurationSeconds, media.Available).ShouldBe((SocialAssetKind.Video, 20d, true));
        media.WorkingUrl.ShouldNotBeNull();
        (media.Feed, media.Vertical, media.FeedRender, media.VerticalRender).ShouldBe((null, null, null, null));
        media.Video.ShouldBe(new SocialPostVideoResponse(SocialVideoState.AsIs, 20, null, null));

        await SendNowAsync(s.SuperAdmin, draft.Id);
        (await _social.PublishDueAsync()).ShouldBe(2);

        var sent = await GetAsync(s.Staff, draft.Id);
        sent.Status.ShouldBe(SocialPostStatus.Published);
        Target(sent, SocialPlatform.Facebook).Permalink.ShouldNotBeNull().ShouldStartWith("https://facebook.test/reel/");
        Target(sent, SocialPlatform.Instagram).Permalink.ShouldNotBeNull().ShouldStartWith("https://instagram.test/p/");
        Meta.Published.Select(p => (p.Where, p.Caption)).ShouldBe([("facebook:reel", Caption), ("instagram:reel", Caption)], ignoreOrder: true);
        // each platform is handed a link to the library's own copy, never the file
        Meta.Published.ShouldAllBe(p => p.Pictures.Single().StartsWith($"{SocialPublishingApiFactory.PublicAddress}/api/content-store/objects/"));
        var prepared = Meta.Containers.ShouldHaveSingleItem();
        (prepared.Reel, prepared.Story, prepared.ImageUrl, prepared.ThumbOffsetMs).ShouldBe((true, false, null, null));
        Meta.PagePhotos.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_video_is_a_story_on_both_platforms_without_its_text()
    {
        var s = await ReadyAsync();
        var video = await VideoAsync(s.Staff, seconds: 45);
        var draft = await CreateAsync(s.Staff, Body(Caption, [video], (s.Facebook, "story"), (s.Instagram, "story")));
        draft.Problems.ShouldBeEmpty();

        await SendNowAsync(s.SuperAdmin, draft.Id);
        await _social.PublishDueAsync();

        (await GetAsync(s.Staff, draft.Id)).Status.ShouldBe(SocialPostStatus.Published);
        Meta.Published.Select(p => (p.Where, p.Caption)).ShouldBe([("facebook:story", null), ("instagram:story", null)], ignoreOrder: true);
        var prepared = Meta.Containers.ShouldHaveSingleItem();
        (prepared.Story, prepared.Reel, prepared.Caption).ShouldBe((true, false, null));
        prepared.VideoUrl.ShouldNotBeNull();
    }

    [Fact]
    public async Task What_a_post_with_a_video_holds_is_checked()
    {
        var s = await ReadyAsync();
        var video = await VideoAsync(s.Staff);
        var twoMinutes = await VideoAsync(s.Staff, seconds: 120);
        var pool = await _social.PictureAsync(s.Staff, "pool.jpg");

        var options = await (await Client.GetAsync($"{Posts}/options", s.Staff.AccessToken)).ReadAsync<SocialPostOptionsResponse>();
        options.Accounts.ShouldAllBe(a => a.Placements.Contains(SocialPlacement.Reel));
        (options.Limits.MinVideoSeconds, options.Limits.StorySeconds, options.Limits.InstagramReelSeconds, options.Limits.FacebookReelSeconds, options.Limits.VideoTitle)
            .ShouldBe((3d, 60, 900, 90, 60));

        (await CreateAsync(s.Staff, Body(Caption, [video, pool.Id], (s.Instagram, "reel")))).Problems.ShouldBe(
        [
            "A video goes out on its own: take the pictures out of the post, or the video.",
            "Instagram reel takes exactly one video.",
        ]);
        (await CreateAsync(s.Staff, Body(Caption, [pool.Id], (s.Facebook, "reel")))).Problems.ShouldBe(["Facebook reel takes exactly one video."]);
        (await CreateAsync(s.Staff, Body(Caption, [video], (s.Facebook, "feed")))).Problems.ShouldBe(["Facebook post: a video goes out as a reel or a story."]);

        var tooLong = await CreateAsync(s.Staff, Body(Caption, [twoMinutes], (s.Facebook, "reel"), (s.Instagram, "reel"), (s.Instagram, "story")));
        tooLong.Problems.ShouldBe(
        [
            "Facebook reel: the video is 2:00 long, and at most 1:30 is taken. Cut it shorter.",
            "Instagram story: the video is 2:00 long, and at most 1:00 is taken. Cut it shorter.",
        ]);
        await (await Client.PostEmptyAsync($"{Posts}/{tooLong.Id}/publish", s.SuperAdmin.AccessToken)).ShouldFailWithAsync(422, ErrorCodes.SocialPostNotReady);

        // cut to a minute, every place takes it
        var cut = await CutAsync(s.Staff, tooLong, new { start = 10, end = 70 });
        cut.Problems.ShouldBeEmpty();
        cut.Media[0].Video!.Seconds.ShouldBe(60);
        // tidy: no file is left waiting to be made
        (await Client.DeleteAsync($"{Posts}/{tooLong.Id}/media/{tooLong.Media[0].Id}/video", s.Staff.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
    }

    [Fact]
    public async Task A_cut_is_checked_kept_and_dropped_and_only_those_who_draft_cut()
    {
        var s = await ReadyAsync();
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(s.SuperAdmin, RoleCodes.Admin, DomainCodes.Design);
        // the area's one settings row is shared with every other test class: this test needs the company to have no logo
        (await Client.PutJsonAsync("/api/social/settings/branding", new { logoAssetId = (long?)null, captionSignOff = (string?)null }, s.SuperAdmin.AccessToken))
            .IsSuccessStatusCode.ShouldBeTrue();
        var draft = await CreateAsync(s.Staff, Body(Caption, [await VideoAsync(s.Staff)], (s.Instagram, "reel")));
        var url = $"{Posts}/{draft.Id}/media/{draft.Media[0].Id}/video";

        async Task RefusedAsync(object cut, string field)
        {
            var refused = await (await Client.PutJsonAsync(url, cut, s.Staff.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
            refused.Errors!.Keys.ShouldBe([field]);
        }

        await RefusedAsync(new { start = 0, end = 25 }, "end");
        await RefusedAsync(new { start = 10, end = 12 }, "end");
        await RefusedAsync(new { start = 5, end = 3 }, "end");
        await RefusedAsync(new { start = 19 }, "start");
        await RefusedAsync(new { start = -1 }, "start");
        await RefusedAsync(new { start = 0, end = 10, coverAt = 11 }, "coverAt");
        await RefusedAsync(new { start = 0, logo = true }, "logo");
        await RefusedAsync(new { start = 0, title = new string('x', 61) }, "title");
        await RefusedAsync(new { start = 0, title = "فيلا رزق" }, "title");

        await (await Client.PutAsync(url, System.Net.Http.Json.JsonContent.Create(new { start = 0, end = 10 }))).ShouldFailWithAsync(401, ErrorCodes.Unauthenticated);
        await (await Client.PutJsonAsync(url, new { start = 0, end = 10 }, designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        // a picture has no cut
        var pool = await _social.PictureAsync(s.Staff, "pool.jpg");
        var picture = await CreateAsync(s.Staff, Body(Caption, [pool.Id], (s.Instagram, "feed")));
        await (await Client.PutJsonAsync($"{Posts}/{picture.Id}/media/{picture.Media[0].Id}/video", new { start = 0 }, s.Staff.AccessToken))
            .ShouldFailWithAsync(404, ErrorCodes.NotFound);

        var cut = await CutAsync(s.Staff, draft, new { start = 2, end = 12, fill = true, coverAt = 3, title = "  Villa Rizk  " });
        cut.Media[0].Video.ShouldBe(new SocialPostVideoResponse(
            SocialVideoState.Processing, 10, new SocialVideoCutResponse(2, 12, true, 3, "Villa Rizk", false), null));
        cut.Problems.ShouldBeEmpty();

        // a cut that keeps everything and adds nothing asks for no file: the library's copy goes out
        (await CutAsync(s.Staff, draft, new { start = 0 })).Media[0].Video.ShouldBe(new SocialPostVideoResponse(SocialVideoState.AsIs, 20, null, null));

        await CutAsync(s.Staff, draft, new { start = 5 });
        var dropped = await Client.DeleteAsync(url, s.Staff.AccessToken);
        (await dropped.ReadAsync<SocialPostResponse>()).Media[0].Video!.State.ShouldBe(SocialVideoState.AsIs);
        await (await Client.DeleteAsync(url, designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task A_post_waits_for_its_cut_to_be_made_and_goes_out_with_it()
    {
        var s = await ReadyAsync();
        var draft = await CreateAsync(s.Staff, Body(Caption, [await VideoAsync(s.Staff)], (s.Facebook, "reel"), (s.Instagram, "reel")));
        (await CutAsync(s.Staff, draft, new { start = 1, end = 9, coverAt = 2.5 })).Media[0].Video!.State.ShouldBe(SocialVideoState.Processing);

        await SendNowAsync(s.SuperAdmin, draft.Id);
        await _social.PublishDueAsync();

        var waiting = await GetAsync(s.Staff, draft.Id);
        waiting.Status.ShouldBe(SocialPostStatus.Publishing);
        waiting.Targets.ShouldAllBe(t => t.Status == SocialTargetStatus.Pending && t.ErrorMessage == Waiting);
        Meta.Published.ShouldBeEmpty();
        // not looked at again before its minute is up
        (await _social.PublishDueAsync()).ShouldBe(0);

        await MadeAsync(draft.Media[0].Id);
        await ItsTimeAsync(draft.Id);
        await _social.PublishDueAsync();

        var sent = await GetAsync(s.Staff, draft.Id);
        sent.Status.ShouldBe(SocialPostStatus.Published);
        sent.Targets.ShouldAllBe(t => t.Status == SocialTargetStatus.Published && t.ErrorMessage == null);
        var video = sent.Media[0].Video.ShouldNotBeNull();
        (video.State, video.Seconds).ShouldBe((SocialVideoState.Ready, 8d));
        video.Url.ShouldNotBeNull();
        (await Client.GetStringAsync(video.Url)).ShouldBe("The cut.");
        Meta.Published.Select(p => p.Where).ShouldBe(["facebook:reel", "instagram:reel"], ignoreOrder: true);
        // Instagram is told which moment of the cut is its cover
        Meta.Containers.ShouldHaveSingleItem().ThumbOffsetMs.ShouldBe(2500);
    }

    [Fact]
    public async Task A_video_that_isn_t_9_16_is_fitted_before_it_goes_out_and_one_that_can_t_be_made_fails_its_post()
    {
        var s = await ReadyAsync();
        var landscape = await VideoAsync(s.Staff, 1920, 1080);
        var draft = await CreateAsync(s.Staff, Body(Caption, [landscape], (s.Instagram, "reel")));
        draft.Media[0].Video!.State.ShouldBe(SocialVideoState.ToFit);
        draft.Problems.ShouldBeEmpty();

        await SendNowAsync(s.SuperAdmin, draft.Id);
        await _social.PublishDueAsync();
        (await GetAsync(s.Staff, draft.Id)).Targets.ShouldHaveSingleItem().ErrorMessage.ShouldBe(Waiting);

        // the worker asks for the fitted file, and can't make one of bytes that aren't a video
        await _social.PrepareAllAsync();
        var failed = await GetAsync(s.Staff, draft.Id);
        failed.Media[0].Video!.State.ShouldBe(SocialVideoState.Failed);
        failed.Media[0].Video!.Cut.ShouldBeNull();

        await ItsTimeAsync(draft.Id);
        await _social.PublishDueAsync();

        var after = await GetAsync(s.Staff, draft.Id);
        after.Status.ShouldBe(SocialPostStatus.Failed);
        after.Targets.ShouldHaveSingleItem().ErrorMessage.ShouldBe(
            "Walkthrough couldn't be made ready for a reel or a story. Open its cut and save it again, then send the post again.");
        after.Problems.ShouldBe(
            ["Walkthrough couldn't be made ready for a reel or a story. Open its cut and save it again, or take the video out of the post."]);
        Meta.Published.ShouldBeEmpty();
    }

    /// <summary>The whole way with the real ffmpeg: a video is sent to the library, prepared, cut and sent out.</summary>
    [NeedsFfmpegFact]
    public async Task A_real_video_is_prepared_cut_and_sent()
    {
        var s = await ReadyAsync();
        var folder = Directory.CreateTempSubdirectory("social-test-video-");
        byte[] bytes;
        try
        {
            var path = Path.Combine(folder.FullName, "clip.mp4");
            var made = System.Diagnostics.Process.Start("ffmpeg",
            [
                "-hide_banner", "-loglevel", "error", "-f", "lavfi", "-i", "testsrc=duration=5:size=1280x720:rate=30",
                "-f", "lavfi", "-i", "sine=frequency=440:duration=5", "-pix_fmt", "yuv420p", "-c:a", "aac", "-shortest", path,
            ])!;
            await made.WaitForExitAsync();
            bytes = await File.ReadAllBytesAsync(path);
        }
        finally
        {
            folder.Delete(recursive: true);
        }

        var added = await _social.UploadAsync(s.Staff, "Site visit.mp4", bytes);
        (added.Kind, added.Status).ShouldBe((SocialAssetKind.Video, SocialAssetStatus.Processing));
        await _social.PrepareAllAsync();

        var detail = await (await Client.GetAsync($"{Assets}/{added.Id}", s.Staff.AccessToken)).ReadAsync<SocialAssetDetailResponse>();
        var asset = detail.Asset;
        (asset.Status, asset.Name, asset.Width, asset.Height).ShouldBe((SocialAssetStatus.Ready, "Site visit", 1280, 720));
        asset.DurationSeconds.ShouldNotBeNull().ShouldBe(5, 0.3);
        asset.ThumbnailUrl.ShouldNotBeNull();
        detail.WorkingContentType.ShouldBe("video/mp4");
        Encoding.ASCII.GetString(await Client.GetByteArrayAsync(detail.WorkingUrl!), 4, 4).ShouldBe("ftyp");
        var videos = await (await Client.GetAsync($"{Assets}?kind=video&pageSize=100", s.Staff.AccessToken)).ReadAsync<SocialAssetsResponse>();
        videos.Items.ShouldContain(i => i.Id == added.Id);
        videos.Items.ShouldAllBe(i => i.Kind == SocialAssetKind.Video);
        (await (await Client.GetAsync($"{Assets}?kind=photo&pageSize=100", s.Staff.AccessToken)).ReadAsync<SocialAssetsResponse>())
            .Items.ShouldNotContain(i => i.Id == added.Id);

        var draft = await CreateAsync(s.Staff, Body(Caption, [added.Id], (s.Instagram, "reel")));
        draft.Media[0].Video!.State.ShouldBe(SocialVideoState.ToFit);
        await CutAsync(s.Staff, draft, new { start = 1, end = 4, fill = true, title = "Villa Rizk" });
        await _social.PrepareAllAsync();

        var ready = (await GetAsync(s.Staff, draft.Id)).Media[0].Video.ShouldNotBeNull();
        (ready.State, ready.Seconds).ShouldBe((SocialVideoState.Ready, 3d));
        Encoding.ASCII.GetString(await Client.GetByteArrayAsync(ready.Url!), 4, 4).ShouldBe("ftyp");

        await SendNowAsync(s.SuperAdmin, draft.Id);
        await _social.PublishDueAsync();
        (await GetAsync(s.Staff, draft.Id)).Status.ShouldBe(SocialPostStatus.Published);
        Meta.Published.ShouldHaveSingleItem().Where.ShouldBe("instagram:reel");
    }
}

/// <summary>A test that needs ffmpeg on the PATH: skipped, saying so, where it isn't installed.</summary>
public sealed class NeedsFfmpegFactAttribute : FactAttribute
{
    public NeedsFfmpegFactAttribute()
    {
        var found = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Any(dir => File.Exists(Path.Combine(dir, "ffmpeg")) || File.Exists(Path.Combine(dir, "ffmpeg.exe")));
        if (!found)
        {
            Skip = "Needs ffmpeg on the PATH.";
        }
    }
}
