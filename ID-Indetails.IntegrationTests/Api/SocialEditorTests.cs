using System.Net.Http.Headers;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SkiaSharp;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// A post's pictures as edited by hand, and what the area adds to its posts: the logo and the closing line
/// (docs/social-media.md, "The image editor").
/// </summary>
public class SocialEditorTests : IClassFixture<SocialPublishingApiFactory>
{
    private const string Posts = "/api/social/posts";
    private const string Branding = "/api/social/settings/branding";

    private readonly SocialPublishingApiFactory _api;
    private readonly AuthTestSteps _steps;
    private readonly SocialTestSteps _social;

    public SocialEditorTests(SocialPublishingApiFactory api)
    {
        _api = api;
        _steps = new AuthTestSteps(api);
        _social = new SocialTestSteps(api, _steps);
        ((MemoryCache)api.Services.GetRequiredService<IMemoryCache>()).Clear();
        api.Meta.Reset();
    }

    private HttpClient Client => _steps.Client;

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

    private async Task<SocialPostResponse> OkAsync(Task<HttpResponseMessage> call)
    {
        var response = await call;
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<SocialPostResponse>();
    }

    /// <summary>A post with one picture (3000 × 2000 in the library) going to an account's feed, or as a story.</summary>
    private async Task<SocialPostResponse> PostAsync(Setup s, long account, string placement = "feed")
    {
        var pool = await _social.PictureAsync(s.Staff, "pool.jpg");
        return await OkAsync(Client.PostJsonAsync(Posts, new
        {
            caption = "A villa above the sea.",
            media = new object[] { new { assetId = pool.Id, altText = "The pool" } },
            targets = new object[] { new { accountId = account, placement } },
        }, s.Staff.AccessToken));
    }

    /// <summary>What the editor sends: the picture it made, and its own state to carry on from.</summary>
    private Task<HttpResponseMessage> EditAsync(AuthResponse who, long postId, long mediaId, string shape, byte[] picture, string? state = """{"crop":{"ratio":"1:1"}}""")
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent(picture), "file", "edited.jpg" } };
        if (state is not null)
        {
            form.Add(new StringContent(state), "designState");
        }

        var request = new HttpRequestMessage(HttpMethod.Put, $"{Posts}/{postId}/media/{mediaId}/renders/{shape}") { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", who.AccessToken);
        return Client.SendAsync(request);
    }

    private async Task<(int Width, int Height, SKEncodedImageFormat Format)> DownloadedAsync(string link)
        => SocialTestSteps.Read(await Client.GetByteArrayAsync(link.StartsWith(SocialPublishingApiFactory.PublicAddress) ? link[SocialPublishingApiFactory.PublicAddress.Length..] : link));

    [Fact]
    public async Task What_the_editor_made_is_what_goes_out()
    {
        var s = await ReadyAsync();
        var post = await PostAsync(s, s.Instagram);
        var picture = post.Media.Single();
        (picture.FeedRender, picture.VerticalRender).ShouldBe((null, null));

        // a square cut out by hand, where the automatic fit would have kept the whole 3:2 picture
        var edited = await OkAsync(EditAsync(s.Staff, post.Id, picture.Id, "feed", SocialTestSteps.Jpeg(2000, 2000)));

        var render = edited.Media.Single().FeedRender.ShouldNotBeNull();
        (render.Width, render.Height, render.Edited).ShouldBe((1440, 1440, true));
        (await DownloadedAsync(render.Url!)).ShouldBe((1440, 1440, SKEncodedImageFormat.Jpeg));
        edited.Media.Single().VerticalRender.ShouldBeNull();

        var again = await (await Client.GetAsync($"{Posts}/{post.Id}/media/{picture.Id}/renders/feed", s.Staff.AccessToken)).ReadAsync<SocialRenderDetailResponse>();
        (again.Shape, again.Edited, again.DesignState).ShouldBe((SocialShape.Feed, true, """{"crop":{"ratio":"1:1"}}"""));
        await (await Client.GetAsync($"{Posts}/{post.Id}/media/{picture.Id}/renders/vertical", s.Staff.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);

        await OkAsync(Client.PostEmptyAsync($"{Posts}/{post.Id}/publish", s.SuperAdmin.AccessToken));
        await _social.PublishDueAsync();

        (await OkAsync(Client.GetAsync($"{Posts}/{post.Id}", s.Staff.AccessToken))).Status.ShouldBe(SocialPostStatus.Published);
        (await DownloadedAsync(_api.Meta.Published.Single().Pictures.Single())).ShouldBe((1440, 1440, SKEncodedImageFormat.Jpeg));
        // once it is out, its pictures can't be edited
        await (await EditAsync(s.Staff, post.Id, picture.Id, "feed", SocialTestSteps.Jpeg(1000, 1000))).ShouldFailWithAsync(422, ErrorCodes.SocialPostLocked);
    }

    [Fact]
    public async Task An_edit_is_replaced_by_the_next_and_undone_back_to_the_automatic_fit()
    {
        var s = await ReadyAsync();
        var post = await PostAsync(s, s.Instagram);
        var picture = post.Media.Single();
        var first = (await OkAsync(EditAsync(s.Staff, post.Id, picture.Id, "feed", SocialTestSteps.Jpeg(1200, 1200)))).Media.Single().FeedRender!;

        var second = (await OkAsync(EditAsync(s.Staff, post.Id, picture.Id, "feed", SocialTestSteps.Jpeg(1000, 1250), state: null))).Media.Single().FeedRender!;

        (second.Width, second.Height, second.Edited).ShouldBe((1000, 1250, true));
        // what the first edit stored is gone
        ((int)(await Client.GetAsync(first.Url)).StatusCode).ShouldBe(404);

        var undone = await OkAsync(Client.DeleteAsync($"{Posts}/{post.Id}/media/{picture.Id}/renders/feed", s.Staff.AccessToken));
        undone.Media.Single().FeedRender.ShouldBeNull();
        ((int)(await Client.GetAsync(second.Url)).StatusCode).ShouldBe(404);
        // undoing what was never edited changes nothing
        (await Client.DeleteAsync($"{Posts}/{post.Id}/media/{picture.Id}/renders/vertical", s.Staff.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();

        await OkAsync(Client.PostEmptyAsync($"{Posts}/{post.Id}/publish", s.SuperAdmin.AccessToken));
        await _social.PublishDueAsync();
        (await DownloadedAsync(_api.Meta.Published.Single().Pictures.Single())).ShouldBe((1440, 960, SKEncodedImageFormat.Jpeg));
    }

    [Fact]
    public async Task Only_a_picture_of_the_placement_s_shape_is_taken()
    {
        var s = await ReadyAsync();
        var post = await PostAsync(s, s.Instagram, "story");
        var picture = post.Media.Single();

        var story = await OkAsync(EditAsync(s.Staff, post.Id, picture.Id, "vertical", SocialTestSteps.Jpeg(1440, 2560)));
        var render = story.Media.Single().VerticalRender.ShouldNotBeNull();
        (render.Width, render.Height).ShouldBe((1080, 1920));

        var wide = await (await EditAsync(s.Staff, post.Id, picture.Id, "vertical", SocialTestSteps.Jpeg(1600, 900))).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        wide.Errors!["file"].ShouldContain(e => e.Contains("9:16"));
        await (await EditAsync(s.Staff, post.Id, picture.Id, "feed", SocialTestSteps.Jpeg(900, 1600))).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await EditAsync(s.Staff, post.Id, picture.Id, "feed", SocialTestSteps.Jpeg(300, 300))).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await EditAsync(s.Staff, post.Id, picture.Id, "feed", "not a picture at all"u8.ToArray())).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        var state = await (await EditAsync(s.Staff, post.Id, picture.Id, "feed", SocialTestSteps.Jpeg(1000, 1000), state: "{ not json"))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        state.Errors!.Keys.ShouldBe(["designState"]);
        await (await EditAsync(s.Staff, post.Id, 987_654_321, "feed", SocialTestSteps.Jpeg(1000, 1000))).ShouldFailWithAsync(404, ErrorCodes.NotFound);

        // nothing refused was kept
        (await OkAsync(Client.GetAsync($"{Posts}/{post.Id}", s.Staff.AccessToken))).Media.Single().FeedRender.ShouldBeNull();
    }

    [Fact]
    public async Task Editing_a_scheduled_post_s_picture_is_a_change_like_any_other()
    {
        var s = await ReadyAsync();
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(s.SuperAdmin, RoleCodes.Admin, DomainCodes.Design);
        var post = await PostAsync(s, s.Instagram);
        var picture = post.Media.Single();
        await OkAsync(Client.PostJsonAsync($"{Posts}/{post.Id}/schedule", new { scheduledAt = DateTime.UtcNow.AddHours(3) }, s.SuperAdmin.AccessToken));

        // whoever publishes edits it and it stays scheduled
        (await OkAsync(EditAsync(s.SuperAdmin, post.Id, picture.Id, "feed", SocialTestSteps.Jpeg(1000, 1000)))).Status.ShouldBe(SocialPostStatus.Scheduled);
        // anyone else takes it back to whoever approves
        var waiting = await OkAsync(EditAsync(s.Staff, post.Id, picture.Id, "feed", SocialTestSteps.Jpeg(1200, 1200)));
        waiting.Status.ShouldBe(SocialPostStatus.AwaitingApproval);
        waiting.ApprovedBy.ShouldBeNull();

        await (await EditAsync(designAdmin, post.Id, picture.Id, "feed", SocialTestSteps.Jpeg(1000, 1000))).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.DeleteAsync($"{Posts}/{post.Id}/media/{picture.Id}/renders/feed", designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.GetAsync($"{Posts}/{post.Id}/media/{picture.Id}/renders/feed", designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task The_logo_is_a_library_picture_kept_for_as_long_as_it_is_the_logo()
    {
        var s = await ReadyAsync();
        var logo = await _social.PictureAsync(s.Staff, "logo.jpg", 800, 800);

        async Task<SocialSettingsResponse> SetAsync(object body)
        {
            var response = await Client.PutJsonAsync(Branding, body, s.SuperAdmin.AccessToken);
            response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
            return await response.ReadAsync<SocialSettingsResponse>();
        }

        async Task<SocialAssetResponse> ItemAsync()
            => (await (await Client.GetAsync($"/api/social/assets/{logo.Id}", s.Staff.AccessToken)).ReadAsync<SocialAssetDetailResponse>()).Asset;

        // drafting isn't deciding what the company's posts carry
        await (await Client.PutJsonAsync(Branding, new { logoAssetId = logo.Id }, s.Staff.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.PutJsonAsync(Branding, new { logoAssetId = 987_654_321 }, s.SuperAdmin.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.PutJsonAsync(Branding, new { captionSignOff = new string('x', 501) }, s.SuperAdmin.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);

        var set = await SetAsync(new { logoAssetId = logo.Id, captionSignOff = "  ID InDetails · Beirut  " });

        set.CaptionSignOff.ShouldBe("ID InDetails · Beirut");
        set.MaxSignOffLength.ShouldBe(500);
        var shown = set.Logo.ShouldNotBeNull();
        (shown.AssetId, shown.Name, shown.Width, shown.Height).ShouldBe((logo.Id, "logo", 800, 800));
        (await Client.GetAsync(shown.Url)).IsSuccessStatusCode.ShouldBeTrue();
        // everyone in the area reads it, and the storage settings weren't touched
        var read = await (await Client.GetAsync("/api/social/settings", s.Staff.AccessToken)).ReadAsync<SocialSettingsResponse>();
        (read.Logo!.AssetId, read.CaptionSignOff).ShouldBe((logo.Id, "ID InDetails · Beirut"));

        // it stays in the library however old it is, and can't be removed
        var kept = await ItemAsync();
        (kept.InUse, kept.DeletesOn).ShouldBe((true, null));
        await (await Client.DeleteAsync($"/api/social/assets/{logo.Id}", s.Staff.AccessToken)).ShouldFailWithAsync(422, ErrorCodes.SocialAssetInUse);
        await using (var db = _api.Database.CreateContext())
        {
            var longAgo = DateTime.UtcNow.AddDays(-800);
            await db.SocialAssets.Where(a => a.Id == logo.Id).ExecuteUpdateAsync(set => set.SetProperty(a => a.CreatedAt, longAgo));
        }

        await _social.CleanUpAsync();
        (await ItemAsync()).Status.ShouldBe(SocialAssetStatus.Ready);

        // saving the storage settings leaves the logo and the closing line alone
        (await Client.PutJsonAsync("/api/social/settings", new { keepOriginals = true, retentionDays = 90 }, s.SuperAdmin.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
        (await (await Client.GetAsync("/api/social/settings", s.Staff.AccessToken)).ReadAsync<SocialSettingsResponse>()).Logo!.AssetId.ShouldBe(logo.Id);

        var cleared = await SetAsync(new { logoAssetId = (long?)null, captionSignOff = " " });
        (cleared.Logo, cleared.CaptionSignOff).ShouldBe((null, null));
        (await ItemAsync()).InUse.ShouldBeFalse();
        ((int)(await Client.DeleteAsync($"/api/social/assets/{logo.Id}", s.Staff.AccessToken)).StatusCode).ShouldBe(204);
    }
}
