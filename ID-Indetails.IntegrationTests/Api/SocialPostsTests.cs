using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SkiaSharp;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// Same API with Meta switched on (answered by <see cref="ApiFactory.Meta"/>) and a public address, so the links the
/// platforms are given are whole. The publishing job is off: each test runs it by hand.
/// </summary>
public sealed class SocialPublishingApiFactory : ApiFactory
{
    public const string PublicAddress = "https://hourline.test";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Social:Meta:Enabled", "true");
        builder.UseSetting("Social:Meta:AppId", "1000");
        builder.UseSetting("Social:Meta:AppSecret", "not a real secret");
        builder.UseSetting("Social:Meta:AccessToken", "not a real token");
        builder.UseSetting("Social:Meta:PageId", "111");
        builder.UseSetting("Social:Publishing:PublicBaseUrl", PublicAddress);
    }
}

/// <summary>Social media posts and their way out to the platforms (docs/social-media.md, "Posts" and "Publishing").</summary>
public class SocialPostsTests : IClassFixture<SocialPublishingApiFactory>
{
    private const string Posts = "/api/social/posts";

    private readonly SocialPublishingApiFactory _api;
    private readonly AuthTestSteps _steps;
    private readonly SocialTestSteps _social;

    public SocialPostsTests(SocialPublishingApiFactory api)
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

    /// <summary>People, and the Page and Instagram account found by a connection check.</summary>
    private async Task<Setup> ReadyAsync()
    {
        var (superAdmin, staff) = await _social.PeopleAsync();
        var check = await Client.PostEmptyAsync("/api/social/connection/check", superAdmin.AccessToken);
        var connection = await check.ReadAsync<SocialConnectionResponse>();
        return new Setup(
            superAdmin, staff,
            connection.Accounts.Single(a => a is { Platform: SocialPlatform.Facebook, Status: SocialAccountStatus.Ok }).Id,
            connection.Accounts.Single(a => a is { Platform: SocialPlatform.Instagram, Status: SocialAccountStatus.Ok }).Id);
    }

    private static object Body(string caption, IEnumerable<long> pictures, params (long Account, string Placement, string? Caption)[] targets)
        => new
        {
            caption,
            media = pictures.Select(id => new { assetId = id, altText = (string?)null }).ToArray(),
            targets = targets.Select(t => new { accountId = t.Account, placement = t.Placement, caption = t.Caption }).ToArray(),
        };

    private async Task<SocialPostResponse> CreateAsync(AuthResponse who, object body)
    {
        var response = await Client.PostJsonAsync(Posts, body, who.AccessToken);
        ((int)response.StatusCode).ShouldBe(201, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<SocialPostResponse>();
    }

    private async Task<SocialPostResponse> GetAsync(AuthResponse who, long id)
    {
        var response = await Client.GetAsync($"{Posts}/{id}", who.AccessToken);
        ((int)response.StatusCode).ShouldBe(200, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<SocialPostResponse>();
    }

    private async Task<SocialPostResponse> SendNowAsync(AuthResponse who, long id)
    {
        var response = await Client.PostEmptyAsync($"{Posts}/{id}/publish", who.AccessToken);
        ((int)response.StatusCode).ShouldBe(200, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<SocialPostResponse>();
    }

    /// <summary>The picture a platform would download from the link it was given.</summary>
    private async Task<(int Width, int Height, SKEncodedImageFormat Format)> DownloadedAsync(string link)
    {
        link.ShouldStartWith($"{SocialPublishingApiFactory.PublicAddress}/api/content-store/objects/");
        return SocialTestSteps.Read(await Client.GetByteArrayAsync(link[SocialPublishingApiFactory.PublicAddress.Length..]));
    }

    private static SocialPostTargetResponse Target(SocialPostResponse post, SocialPlatform platform)
        => post.Targets.Single(t => t.Platform == platform);

    private async Task ItsTimeAsync(long targetId)
    {
        await using var db = _api.Database.CreateContext();
        await db.SocialPostTargets.Where(t => t.Id == targetId)
            .ExecuteUpdateAsync(set => set.SetProperty(t => t.NextAttemptAt, DateTime.UtcNow.AddSeconds(-1)));
    }

    [Fact]
    public async Task A_draft_is_written_checked_listed_and_changed()
    {
        var s = await ReadyAsync();
        var pool = await _social.PictureAsync(s.Staff, "pool.jpg");
        var stairs = await _social.PictureAsync(s.Staff, "stairs.jpg", 2000, 4000);

        var options = await (await Client.GetAsync($"{Posts}/options", s.Staff.AccessToken)).ReadAsync<SocialPostOptionsResponse>();
        options.Configured.ShouldBeTrue();
        options.Accounts.Single(a => a.Id == s.Instagram).Placements.ShouldBe([SocialPlacement.Feed, SocialPlacement.Story, SocialPlacement.Reel]);
        (options.Limits.InstagramCaption, options.Limits.InstagramHashtags, options.Limits.InstagramPictures).ShouldBe((2200, 30, 10));

        var draft = await CreateAsync(s.Staff, new
        {
            caption = "  A villa above the sea. #architecture  ",
            pillar = "Projects",
            media = new object[] { new { assetId = pool.Id, altText = "The pool at dusk" }, new { assetId = stairs.Id } },
            targets = new object[]
            {
                new { accountId = s.Instagram, placement = "feed" },
                new { accountId = s.Facebook, placement = "feed", caption = "On Facebook too." },
            },
        });

        draft.Status.ShouldBe(SocialPostStatus.Draft);
        draft.Caption.ShouldBe("A villa above the sea. #architecture");
        draft.Pillar.ShouldBe("Projects");
        draft.Media.Select(m => m.AssetId).ShouldBe([pool.Id, stairs.Id]);
        draft.Media[0].AltText.ShouldBe("The pool at dusk");
        draft.Media[0].Feed.ShouldBe(new SocialPictureFitResponse(0, 0, 3000, 2000, 1440, 960));
        // the tall one loses its top and bottom for the feed
        draft.Media[1].Feed.ShouldBe(new SocialPictureFitResponse(0, 750, 2000, 2500, 1440, 1800));
        draft.Media.ShouldAllBe(m => m.Available && m.ThumbnailUrl != null && m.WorkingUrl != null);
        draft.Targets.ShouldAllBe(t => t.Status == SocialTargetStatus.Pending);
        Target(draft, SocialPlatform.Facebook).Caption.ShouldBe("On Facebook too.");
        draft.Problems.ShouldBeEmpty();
        draft.Warnings.ShouldBe(["One picture has no description for people who can't see it."]);
        // social media's own staff draft; someone who publishes sends
        (draft.CanEdit, draft.CanPublish).ShouldBe((true, false));
        (await GetAsync(s.SuperAdmin, draft.Id)).CanPublish.ShouldBeTrue();

        var changed = await (await Client.PutJsonAsync($"{Posts}/{draft.Id}", new
        {
            caption = "Only the stairs now.",
            media = new object[] { new { assetId = stairs.Id, altText = "The stair hall" } },
            targets = new object[] { new { accountId = s.Instagram, placement = "story" } },
        }, s.Staff.AccessToken)).ReadAsync<SocialPostResponse>();
        changed.Media.Select(m => m.AssetId).ShouldBe([stairs.Id]);
        changed.Pillar.ShouldBeNull();
        changed.Targets.ShouldHaveSingleItem().Placement.ShouldBe(SocialPlacement.Story);
        changed.Warnings.ShouldBeEmpty();

        var listed = await (await Client.GetAsync($"{Posts}?status=draft&pageSize=100", s.Staff.AccessToken)).ReadAsync<SocialPostsResponse>();
        var row = listed.Items.Single(p => p.Id == draft.Id);
        (row.Caption, row.Pictures).ShouldBe(("Only the stairs now.", 1));
        row.ThumbnailUrl.ShouldNotBeNull();
        (listed.CanManage, listed.CanPublish).ShouldBe((true, false));

        // found by its words, and by where it goes
        async Task<IReadOnlyList<long>> FoundAsync(string query)
            => (await (await Client.GetAsync($"{Posts}?pageSize=100&{query}", s.Staff.AccessToken)).ReadAsync<SocialPostsResponse>()).Items.Select(p => p.Id).ToList();
        (await FoundAsync("search=only+the+stairs")).ShouldContain(draft.Id);
        (await FoundAsync("search=nothing+says+this")).ShouldNotContain(draft.Id);
        (await FoundAsync("platform=instagram")).ShouldContain(draft.Id);
        (await FoundAsync("platform=facebook")).ShouldNotContain(draft.Id);
        await (await Client.GetAsync($"{Posts}?search={new string('a', 101)}", s.Staff.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);

        ((int)(await Client.DeleteAsync($"{Posts}/{draft.Id}", s.Staff.AccessToken)).StatusCode).ShouldBe(204);
        await (await Client.GetAsync($"{Posts}/{draft.Id}", s.Staff.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);
    }

    [Fact]
    public async Task What_a_post_holds_is_checked_and_a_post_that_fails_the_checks_is_not_sent()
    {
        var s = await ReadyAsync();
        var pool = await _social.PictureAsync(s.Staff, "pool.jpg");

        var twice = await (await Client.PostJsonAsync(Posts, Body("Twice", [pool.Id, pool.Id]), s.Staff.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        twice.Errors!.Keys.ShouldBe(["media"]);
        await (await Client.PostJsonAsync(Posts, Body("Gone", [987_654_321]), s.Staff.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.PostJsonAsync(Posts, Body("Nowhere", [pool.Id], (987_654_321, "feed", null)), s.Staff.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);

        var draft = await CreateAsync(s.Staff, Body("No picture for Instagram", [], (s.Instagram, "feed", null)));
        draft.Problems.ShouldBe(["Instagram post needs at least one picture."]);
        var refused = await (await Client.PostEmptyAsync($"{Posts}/{draft.Id}/publish", s.SuperAdmin.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.SocialPostNotReady);
        refused.Message.ShouldContain("Instagram post needs at least one picture.");
        Meta.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task Sending_now_puts_one_picture_on_facebook_and_instagram()
    {
        var s = await ReadyAsync();
        var pool = await _social.PictureAsync(s.Staff, "pool.jpg");
        var draft = await CreateAsync(s.Staff, new
        {
            caption = "A villa above the sea.",
            media = new object[] { new { assetId = pool.Id, altText = "The pool at dusk" } },
            targets = new object[]
            {
                new { accountId = s.Facebook, placement = "feed" },
                new { accountId = s.Instagram, placement = "feed", caption = "On Instagram. #villa" },
            },
        });

        // drafting isn't publishing
        await (await Client.PostEmptyAsync($"{Posts}/{draft.Id}/publish", s.Staff.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);

        var sent = await SendNowAsync(s.SuperAdmin, draft.Id);
        sent.Status.ShouldBe(SocialPostStatus.Scheduled);
        sent.ScheduledAt.ShouldNotBeNull();
        Meta.Published.ShouldBeEmpty();

        await _social.PublishDueAsync();

        var post = await GetAsync(s.Staff, draft.Id);
        post.Status.ShouldBe(SocialPostStatus.Published);
        post.PublishedAt.ShouldNotBeNull();
        post.Targets.ShouldAllBe(t => t.Status == SocialTargetStatus.Published && t.PublishedAt != null && t.ErrorMessage == null);
        Target(post, SocialPlatform.Facebook).Permalink!.ShouldStartWith("https://facebook.test/");
        Target(post, SocialPlatform.Instagram).Permalink!.ShouldStartWith("https://instagram.test/p/");

        var onFacebook = Meta.Published.Single(p => p.Where == "facebook:post");
        onFacebook.Caption.ShouldBe("A villa above the sea.");
        Meta.PagePhotos.ShouldHaveSingleItem().AltText.ShouldBe("The pool at dusk");
        var onInstagram = Meta.Published.Single(p => p.Where == "instagram:post");
        onInstagram.Caption.ShouldBe("On Instagram. #villa");
        Meta.Containers.ShouldHaveSingleItem().AltText.ShouldBe("The pool at dusk");
        // what the platforms download is the picture made ready: a JPEG no wider than 1440
        (await DownloadedAsync(onFacebook.Pictures.Single())).ShouldBe((1440, 960, SKEncodedImageFormat.Jpeg));
        (await DownloadedAsync(onInstagram.Pictures.Single())).ShouldBe((1440, 960, SKEncodedImageFormat.Jpeg));

        // it is out: nothing sends it again, and it can't be changed or removed here
        await _social.PublishDueAsync();
        Meta.Published.Count.ShouldBe(2);
        (post.CanEdit, post.CanPublish, post.CanRetry).ShouldBe((false, false, false));
        await (await Client.PutJsonAsync($"{Posts}/{draft.Id}", Body("Changed", [pool.Id]), s.Staff.AccessToken)).ShouldFailWithAsync(422, ErrorCodes.SocialPostLocked);
        await (await Client.DeleteAsync($"{Posts}/{draft.Id}", s.Staff.AccessToken)).ShouldFailWithAsync(422, ErrorCodes.SocialPostLocked);
        await (await Client.PostEmptyAsync($"{Posts}/{draft.Id}/publish", s.SuperAdmin.AccessToken)).ShouldFailWithAsync(422, ErrorCodes.SocialPostLocked);
    }

    [Fact]
    public async Task Several_pictures_go_out_as_one_post_in_order()
    {
        var s = await ReadyAsync();
        var pictures = new[]
        {
            await _social.PictureAsync(s.Staff, "one.jpg"), await _social.PictureAsync(s.Staff, "two.jpg"), await _social.PictureAsync(s.Staff, "three.jpg"),
        };
        var draft = await CreateAsync(s.Staff, Body("Three views", pictures.Select(p => p.Id), (s.Facebook, "feed", null), (s.Instagram, "feed", null)));

        await SendNowAsync(s.SuperAdmin, draft.Id);
        await _social.PublishDueAsync();

        (await GetAsync(s.Staff, draft.Id)).Status.ShouldBe(SocialPostStatus.Published);
        // Facebook: each picture held first, then one post that attaches them
        Meta.PagePhotos.Count.ShouldBe(3);
        Meta.PagePhotos.ShouldAllBe(p => !p.Published && p.Caption == null);
        var onFacebook = Meta.Published.Single(p => p.Where == "facebook:post");
        (onFacebook.Caption, onFacebook.Pictures.Count).ShouldBe(("Three views", 3));
        onFacebook.Pictures.ShouldBe(Meta.PagePhotos.Select(p => p.Url));
        // Instagram: three carousel items, then the carousel that carries the caption
        Meta.Containers.Count(c => c.CarouselItem).ShouldBe(3);
        var carousel = Meta.Containers.Single(c => c.Children is not null);
        (carousel.Caption, carousel.Children!.Count).ShouldBe(("Three views", 3));
        Meta.Published.Single(p => p.Where == "instagram:post").Pictures.Count.ShouldBe(3);
    }

    [Fact]
    public async Task A_story_takes_one_picture_cut_upright()
    {
        var s = await ReadyAsync();
        var pool = await _social.PictureAsync(s.Staff, "pool.jpg");
        var draft = await CreateAsync(s.Staff, Body("", [pool.Id], (s.Facebook, "story", null), (s.Instagram, "story", null)));
        draft.Problems.ShouldBeEmpty();

        await SendNowAsync(s.SuperAdmin, draft.Id);
        await _social.PublishDueAsync();

        (await GetAsync(s.Staff, draft.Id)).Status.ShouldBe(SocialPostStatus.Published);
        var onInstagram = Meta.Published.Single(p => p.Where == "instagram:story");
        Meta.Containers.ShouldHaveSingleItem().Story.ShouldBeTrue();
        (await DownloadedAsync(onInstagram.Pictures.Single())).ShouldBe((1080, 1920, SKEncodedImageFormat.Jpeg));
        (await DownloadedAsync(Meta.Published.Single(p => p.Where == "facebook:story").Pictures.Single())).ShouldBe((1080, 1920, SKEncodedImageFormat.Jpeg));
    }

    [Fact]
    public async Task Text_alone_goes_to_facebook()
    {
        var s = await ReadyAsync();
        var draft = await CreateAsync(s.Staff, Body("The office is closed on Friday.", [], (s.Facebook, "feed", null)));

        await SendNowAsync(s.SuperAdmin, draft.Id);
        await _social.PublishDueAsync();

        (await GetAsync(s.Staff, draft.Id)).Status.ShouldBe(SocialPostStatus.Published);
        var published = Meta.Published.ShouldHaveSingleItem();
        (published.Where, published.Caption, published.Pictures.Count).ShouldBe(("facebook:post", "The office is closed on Friday.", 0));
    }

    [Fact]
    public async Task What_a_platform_refuses_fails_that_place_only_and_can_be_sent_again()
    {
        var s = await ReadyAsync();
        var pool = await _social.PictureAsync(s.Staff, "pool.jpg");
        var draft = await CreateAsync(s.Staff, Body("A villa", [pool.Id], (s.Facebook, "feed", null), (s.Instagram, "feed", null)));
        Meta.Refuses.Add(nameof(IMetaClient.AddInstagramContainerAsync));

        await SendNowAsync(s.SuperAdmin, draft.Id);
        await _social.PublishDueAsync();

        var partly = await GetAsync(s.SuperAdmin, draft.Id);
        partly.Status.ShouldBe(SocialPostStatus.PartlyPublished);
        Target(partly, SocialPlatform.Facebook).Status.ShouldBe(SocialTargetStatus.Published);
        var failed = Target(partly, SocialPlatform.Instagram);
        failed.Status.ShouldBe(SocialTargetStatus.Failed);
        failed.ErrorMessage!.ShouldContain("The picture's shape isn't supported.");
        partly.CanRetry.ShouldBeTrue();
        await (await Client.PostEmptyAsync($"{Posts}/{draft.Id}/retry", s.Staff.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);

        Meta.Refuses.Clear();
        var again = await Client.PostEmptyAsync($"{Posts}/{draft.Id}/retry", s.SuperAdmin.AccessToken);
        ((int)again.StatusCode).ShouldBe(200, await again.Content.ReadAsStringAsync());
        await _social.PublishDueAsync();

        (await GetAsync(s.SuperAdmin, draft.Id)).Status.ShouldBe(SocialPostStatus.Published);
        // Facebook already had it: only Instagram was sent the second time
        Meta.Published.Count(p => p.Where == "facebook:post").ShouldBe(1);
        Meta.Published.Count(p => p.Where == "instagram:post").ShouldBe(1);
    }

    [Fact]
    public async Task A_post_that_fails_everywhere_becomes_a_draft_again_when_it_is_changed()
    {
        var s = await ReadyAsync();
        var pool = await _social.PictureAsync(s.Staff, "pool.jpg");
        var draft = await CreateAsync(s.Staff, Body("A villa", [pool.Id], (s.Instagram, "feed", null)));
        Meta.Refuses.Add(nameof(IMetaClient.AddInstagramContainerAsync));
        await SendNowAsync(s.SuperAdmin, draft.Id);
        await _social.PublishDueAsync();
        (await GetAsync(s.Staff, draft.Id)).Status.ShouldBe(SocialPostStatus.Failed);

        var changed = await (await Client.PutJsonAsync($"{Posts}/{draft.Id}", Body("A villa, again", [pool.Id], (s.Instagram, "feed", null)), s.Staff.AccessToken))
            .ReadAsync<SocialPostResponse>();

        changed.Status.ShouldBe(SocialPostStatus.Draft);
        changed.ScheduledAt.ShouldBeNull();
        var target = changed.Targets.ShouldHaveSingleItem();
        (target.Status, target.ErrorMessage).ShouldBe((SocialTargetStatus.Pending, null));
    }

    [Fact]
    public async Task A_platform_that_cannot_be_reached_is_tried_again_later_then_gives_up()
    {
        var s = await ReadyAsync();
        var draft = await CreateAsync(s.Staff, Body("Closed on Friday.", [], (s.Facebook, "feed", null)));
        Meta.Unreachable.Add(nameof(IMetaClient.GetPageTokenAsync));
        await SendNowAsync(s.SuperAdmin, draft.Id);

        await _social.PublishDueAsync();
        var waiting = await GetAsync(s.SuperAdmin, draft.Id);
        waiting.Status.ShouldBe(SocialPostStatus.Publishing);
        var target = waiting.Targets.Single();
        target.Status.ShouldBe(SocialTargetStatus.Pending);
        target.ErrorMessage.ShouldNotBeNull();
        // not before its time
        var calls = Meta.Calls;
        await _social.PublishDueAsync();
        Meta.Calls.ShouldBe(calls);

        await ItsTimeAsync(target.Id);
        await _social.PublishDueAsync();
        await ItsTimeAsync(target.Id);
        await _social.PublishDueAsync();

        var givenUp = await GetAsync(s.SuperAdmin, draft.Id);
        givenUp.Status.ShouldBe(SocialPostStatus.Failed);
        givenUp.Targets.Single().Status.ShouldBe(SocialTargetStatus.Failed);
        givenUp.CanRetry.ShouldBeTrue();
        Meta.Published.ShouldBeEmpty();

        // once the platform is back, sending again works
        Meta.Unreachable.Clear();
        await Client.PostEmptyAsync($"{Posts}/{draft.Id}/retry", s.SuperAdmin.AccessToken);
        await _social.PublishDueAsync();
        (await GetAsync(s.SuperAdmin, draft.Id)).Status.ShouldBe(SocialPostStatus.Published);
        Meta.Published.Count.ShouldBe(1);
    }

    [Fact]
    public async Task An_answer_lost_at_the_last_step_is_never_sent_twice()
    {
        var s = await ReadyAsync();
        var pool = await _social.PictureAsync(s.Staff, "pool.jpg");
        var draft = await CreateAsync(s.Staff, Body("A villa", [pool.Id], (s.Facebook, "feed", null), (s.Instagram, "feed", null)));
        // both platforms publish, and neither answer comes back
        Meta.LosesAnswerOf.Add(nameof(IMetaClient.AddPagePhotoAsync));
        Meta.LosesAnswerOf.Add(nameof(IMetaClient.PublishInstagramContainerAsync));

        await SendNowAsync(s.SuperAdmin, draft.Id);
        await _social.PublishDueAsync();

        var post = await GetAsync(s.SuperAdmin, draft.Id);
        // Instagram can say what became of it; Facebook can't, so a person has to
        Target(post, SocialPlatform.Instagram).Status.ShouldBe(SocialTargetStatus.Published);
        var facebook = Target(post, SocialPlatform.Facebook);
        facebook.Status.ShouldBe(SocialTargetStatus.Unknown);
        facebook.ErrorMessage.ShouldNotBeNull();
        post.Status.ShouldBe(SocialPostStatus.PartlyPublished);
        post.CanRetry.ShouldBeFalse();

        Meta.LosesAnswerOf.Clear();
        await _social.PublishDueAsync();
        Meta.Published.Count.ShouldBe(2);

        await (await Client.PostJsonAsync($"{Posts}/{draft.Id}/targets/{facebook.Id}/resolve", new { published = true }, s.Staff.AccessToken))
            .ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        var settled = await (await Client.PostJsonAsync($"{Posts}/{draft.Id}/targets/{facebook.Id}/resolve", new { published = true }, s.SuperAdmin.AccessToken))
            .ReadAsync<SocialPostResponse>();
        settled.Status.ShouldBe(SocialPostStatus.Published);
        await (await Client.PostJsonAsync($"{Posts}/{draft.Id}/targets/{facebook.Id}/resolve", new { published = false }, s.SuperAdmin.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.SocialPostLocked);
    }

    [Fact]
    public async Task A_place_said_not_to_be_out_can_be_sent_again()
    {
        var s = await ReadyAsync();
        var draft = await CreateAsync(s.Staff, Body("Closed on Friday.", [], (s.Facebook, "feed", null)));
        Meta.LosesAnswerOf.Add(nameof(IMetaClient.AddPagePostAsync));
        await SendNowAsync(s.SuperAdmin, draft.Id);
        await _social.PublishDueAsync();
        var unknown = (await GetAsync(s.SuperAdmin, draft.Id)).Targets.Single();
        unknown.Status.ShouldBe(SocialTargetStatus.Unknown);

        var settled = await (await Client.PostJsonAsync($"{Posts}/{draft.Id}/targets/{unknown.Id}/resolve", new { published = false }, s.SuperAdmin.AccessToken))
            .ReadAsync<SocialPostResponse>();

        settled.Status.ShouldBe(SocialPostStatus.Failed);
        settled.CanRetry.ShouldBeTrue();
    }

    [Fact]
    public async Task A_restart_carries_on_from_what_was_saved_and_never_repeats_the_last_step()
    {
        var s = await ReadyAsync();
        var one = await _social.PictureAsync(s.Staff, "one.jpg");
        var two = await _social.PictureAsync(s.Staff, "two.jpg");
        var carriedOn = await CreateAsync(s.Staff, Body("Two views", [one.Id, two.Id], (s.Facebook, "feed", null)));
        var cutAtTheEnd = await CreateAsync(s.Staff, Body("Closed on Friday.", [], (s.Facebook, "feed", null)));
        await SendNowAsync(s.SuperAdmin, carriedOn.Id);
        await SendNowAsync(s.SuperAdmin, cutAtTheEnd.Id);

        // as a restart leaves them: taken by a run that never finished, one before its last step and one after sending it
        await using (var db = _api.Database.CreateContext())
        {
            var longAgo = DateTime.UtcNow.AddMinutes(-11);
            await db.SocialPosts.Where(p => p.Id == carriedOn.Id || p.Id == cutAtTheEnd.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(p => p.Status, SocialPostStatus.Publishing));
            await db.SocialPostTargets.Where(t => t.PostId == carriedOn.Id).ExecuteUpdateAsync(set => set
                .SetProperty(t => t.Status, SocialTargetStatus.Publishing).SetProperty(t => t.PublishingStartedAt, longAgo));
            await db.SocialPostTargets.Where(t => t.PostId == cutAtTheEnd.Id).ExecuteUpdateAsync(set => set
                .SetProperty(t => t.Status, SocialTargetStatus.Publishing).SetProperty(t => t.PublishingStartedAt, longAgo)
                .SetProperty(t => t.Progress, """{"lastStepSent":true}"""));
        }

        await _social.PublishDueAsync();

        (await GetAsync(s.SuperAdmin, carriedOn.Id)).Status.ShouldBe(SocialPostStatus.Published);
        var unsure = await GetAsync(s.SuperAdmin, cutAtTheEnd.Id);
        unsure.Targets.Single().Status.ShouldBe(SocialTargetStatus.Unknown);
        Meta.Published.ShouldHaveSingleItem().Caption.ShouldBe("Two views");
    }

    [Fact]
    public async Task Instagram_s_used_up_allowance_and_a_post_still_being_prepared_both_wait()
    {
        var s = await ReadyAsync();
        var pool = await _social.PictureAsync(s.Staff, "pool.jpg");
        var draft = await CreateAsync(s.Staff, Body("A villa", [pool.Id], (s.Instagram, "feed", null)));
        Meta.Quota = new(50, 50);
        await SendNowAsync(s.SuperAdmin, draft.Id);

        await _social.PublishDueAsync();
        var waiting = (await GetAsync(s.SuperAdmin, draft.Id)).Targets.Single();
        waiting.Status.ShouldBe(SocialTargetStatus.Pending);
        waiting.ErrorMessage.ShouldNotBeNull();
        Meta.Containers.ShouldBeEmpty();

        Meta.Quota = new(3, 50);
        Meta.ContainerStatus = "IN_PROGRESS";
        await ItsTimeAsync(waiting.Id);
        await _social.PublishDueAsync();
        (await GetAsync(s.SuperAdmin, draft.Id)).Targets.Single().Status.ShouldBe(SocialTargetStatus.Pending);
        Meta.Published.ShouldBeEmpty();

        Meta.ContainerStatus = "FINISHED";
        await ItsTimeAsync(waiting.Id);
        await _social.PublishDueAsync();
        (await GetAsync(s.SuperAdmin, draft.Id)).Status.ShouldBe(SocialPostStatus.Published);
        // prepared once, published once
        Meta.Containers.Count.ShouldBe(1);
        Meta.Published.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_picture_in_a_post_stays_in_the_library_until_the_post_is_out_and_its_days_are_up()
    {
        var s = await ReadyAsync();
        var pool = await _social.PictureAsync(s.Staff, "pool.jpg");
        var draft = await CreateAsync(s.Staff, Body("A villa", [pool.Id], (s.Facebook, "feed", null)));

        async Task<SocialAssetResponse> ItemAsync()
            => (await (await Client.GetAsync($"/api/social/assets/{pool.Id}", s.Staff.AccessToken)).ReadAsync<SocialAssetDetailResponse>()).Asset;

        var inUse = await ItemAsync();
        (inUse.InUse, inUse.DeletesOn).ShouldBe((true, null));
        await (await Client.DeleteAsync($"/api/social/assets/{pool.Id}", s.Staff.AccessToken)).ShouldFailWithAsync(422, ErrorCodes.SocialAssetInUse);
        // however old it is, the clean-up leaves it while its post waits
        await using (var db = _api.Database.CreateContext())
        {
            await db.SocialAssets.Where(a => a.Id == pool.Id).ExecuteUpdateAsync(set => set.SetProperty(a => a.CreatedAt, DateTime.UtcNow.AddDays(-200)));
        }

        await _social.CleanUpAsync();
        (await ItemAsync()).Status.ShouldBe(SocialAssetStatus.Ready);

        await SendNowAsync(s.SuperAdmin, draft.Id);
        await _social.PublishDueAsync();
        var readyLink = Meta.Published.Single().Pictures.Single();
        var used = await ItemAsync();
        used.InUse.ShouldBeFalse();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        used.DeletesOn!.Value.ShouldBeInRange(today.AddDays(89), today.AddDays(91));
        await _social.CleanUpAsync();
        (await ItemAsync()).Status.ShouldBe(SocialAssetStatus.Ready);

        // 91 days after the post went out, its files go: the post stays, with its thumbnail
        await using (var db = _api.Database.CreateContext())
        {
            await db.SocialPosts.Where(p => p.Id == draft.Id).ExecuteUpdateAsync(set => set.SetProperty(p => p.PublishedAt, DateTime.UtcNow.AddDays(-91)));
        }

        await _social.CleanUpAsync();
        await (await Client.GetAsync($"/api/social/assets/{pool.Id}", s.Staff.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);
        var kept = await GetAsync(s.Staff, draft.Id);
        kept.Status.ShouldBe(SocialPostStatus.Published);
        var picture = kept.Media.Single();
        (picture.Available, picture.WorkingUrl).ShouldBe((false, null));
        (await Client.GetAsync(picture.ThumbnailUrl)).IsSuccessStatusCode.ShouldBeTrue();
        ((int)(await Client.GetAsync(readyLink[SocialPublishingApiFactory.PublicAddress.Length..])).StatusCode).ShouldBe(404);
    }

    [Fact]
    public async Task Viewers_read_posts_and_everyone_else_is_refused()
    {
        var s = await ReadyAsync();
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(s.SuperAdmin, RoleCodes.Admin, DomainCodes.Design);
        var draft = await CreateAsync(s.Staff, Body("Closed on Friday.", [], (s.Facebook, "feed", null)));

        await (await Client.GetAsync(Posts)).ShouldFailWithAsync(401, ErrorCodes.Unauthenticated);
        await (await Client.GetAsync(Posts, designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.GetAsync($"{Posts}/{draft.Id}", designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.PostJsonAsync(Posts, Body("Mine", []), designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);

        var grant = await Client.PutJsonAsync(
            $"/api/users/{designAdmin.User.Id}/permissions",
            new { changes = new[] { new { code = PermissionCodes.SocialView, action = "grant", reason = "Integration test" } } },
            s.SuperAdmin.AccessToken);
        grant.IsSuccessStatusCode.ShouldBeTrue(await grant.Content.ReadAsStringAsync());

        var seen = await GetAsync(designAdmin, draft.Id);
        (seen.CanEdit, seen.CanPublish).ShouldBe((false, false));
        (await Client.GetAsync($"{Posts}/options", designAdmin.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
        await (await Client.PostJsonAsync(Posts, Body("Mine", []), designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.PutJsonAsync($"{Posts}/{draft.Id}", Body("Theirs", []), designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.DeleteAsync($"{Posts}/{draft.Id}", designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.PostEmptyAsync($"{Posts}/{draft.Id}/publish", designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
    }
}

/// <summary>Posts before Meta is set up on the server: they can be written, but not sent.</summary>
public class SocialPostsNotConfiguredTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);

    [Fact]
    public async Task Without_meta_a_post_is_written_but_cannot_be_sent()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var client = _steps.Client;

        var options = await (await client.GetAsync("/api/social/posts/options", superAdmin.AccessToken)).ReadAsync<SocialPostOptionsResponse>();
        options.Configured.ShouldBeFalse();

        var created = await client.PostJsonAsync("/api/social/posts", new { caption = "A note to ourselves." }, superAdmin.AccessToken);
        ((int)created.StatusCode).ShouldBe(201, await created.Content.ReadAsStringAsync());
        var draft = await created.ReadAsync<SocialPostResponse>();
        draft.Problems.ShouldNotBeEmpty();

        var refused = await client.PostEmptyAsync($"/api/social/posts/{draft.Id}/publish", superAdmin.AccessToken);
        ((int)refused.StatusCode).ShouldBeOneOf(422, 503);
    }
}
