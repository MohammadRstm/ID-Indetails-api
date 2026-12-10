using System.Net;
using System.Security.Cryptography;
using System.Text;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Services.Social.Abstraction;
using ID_Indetails.api.Services.Social.Implementation;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shouldly;

namespace ID_Indetails.UnitTests.Services;

public class MetaGraphClientTests
{
    private static readonly MetaOptions Settings = new()
    {
        Enabled = true, AppId = "1000", AppSecret = "app-secret", AccessToken = "the-token", PageId = "111", GraphVersion = "v27.0",
    };

    /// <summary>Answers every request with one status and body, and keeps what was asked.</summary>
    private sealed class Meta(HttpStatusCode status, string body) : HttpMessageHandler
    {
        /// <summary>Another answer for the requests whose address holds a text.</summary>
        public List<(string Holds, HttpStatusCode Status, string Body)> Otherwise { get; } = [];

        public List<HttpRequestMessage> Asked { get; } = [];

        /// <summary>Each request's form, read as it is sent: the client disposes it afterwards.</summary>
        public List<string> Forms { get; } = [];

        public bool Unreachable { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request);
            Forms.Add(request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken));
            if (Unreachable)
            {
                throw new HttpRequestException("No route to host.");
            }

            var address = request.RequestUri!.PathAndQuery;
            var other = Otherwise.Where(o => address.Contains(o.Holds)).ToList();
            var (itsStatus, itsBody) = other.Count == 0 ? (status, body) : (other[0].Status, other[0].Body);
            return new HttpResponseMessage(itsStatus) { Content = new StringContent(itsBody, Encoding.UTF8, "application/json") };
        }
    }

    private static MetaGraphClient Client(Meta meta)
        => new(new HttpClient(meta), Options.Create(Settings), NullLogger<MetaGraphClient>.Instance);

    private static string Proof()
        => Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes("app-secret"), Encoding.UTF8.GetBytes("the-token")));

    [Fact]
    public async Task The_token_is_inspected_as_the_app_and_read_with_its_permissions()
    {
        var meta = new Meta(HttpStatusCode.OK, """{"data":{"is_valid":true,"scopes":["pages_manage_posts","instagram_basic"],"expires_at":0}}""");

        var token = await Client(meta).InspectTokenAsync();

        token.IsValid.ShouldBeTrue();
        token.Scopes.ShouldBe(["pages_manage_posts", "instagram_basic"]);
        token.ExpiresAt.ShouldBeNull();
        var asked = meta.Asked.ShouldHaveSingleItem();
        asked.RequestUri!.AbsoluteUri.ShouldBe("https://graph.facebook.com/v27.0/debug_token?input_token=the-token");
        asked.Headers.Authorization!.ToString().ShouldBe("Bearer 1000|app-secret");
    }

    [Fact]
    public async Task A_token_with_an_end_says_when()
    {
        var meta = new Meta(HttpStatusCode.OK, """{"data":{"is_valid":true,"scopes":[],"expires_at":1798761600}}""");

        (await Client(meta).InspectTokenAsync()).ExpiresAt.ShouldBe(new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task The_page_is_asked_with_the_token_in_the_header_and_the_app_secret_proof()
    {
        var meta = new Meta(
            HttpStatusCode.OK,
            """{"id":"111","name":"ID InDetails","access_token":"page-token","instagram_business_account":{"id":"222","username":"idindetails"}}""");

        var page = await Client(meta).GetPageAsync();

        page.Id.ShouldBe("111");
        page.Name.ShouldBe("ID InDetails");
        page.CanPublish.ShouldBeTrue();
        page.Instagram!.Id.ShouldBe("222");
        page.Instagram.Username.ShouldBe("idindetails");
        var asked = meta.Asked.ShouldHaveSingleItem();
        asked.Headers.Authorization!.ToString().ShouldBe("Bearer the-token");
        asked.RequestUri!.AbsolutePath.ShouldBe("/v27.0/111");
        asked.RequestUri.Query.ShouldContain($"appsecret_proof={Proof()}");
        asked.RequestUri.Query.ShouldNotContain("the-token");
    }

    [Fact]
    public async Task A_page_without_its_own_token_or_an_instagram_account_says_so()
    {
        var page = await Client(new Meta(HttpStatusCode.OK, """{"id":"111","name":"ID InDetails"}""")).GetPageAsync();

        page.CanPublish.ShouldBeFalse();
        page.Instagram.ShouldBeNull();
    }

    [Fact]
    public async Task Instagram_s_allowance_is_read()
    {
        var meta = new Meta(HttpStatusCode.OK, """{"data":[{"quota_usage":3,"config":{"quota_total":50,"quota_duration":86400}}]}""");

        var quota = await Client(meta).GetInstagramQuotaAsync("222");

        quota.Used.ShouldBe(3);
        quota.Total.ShouldBe(50);
        meta.Asked[0].RequestUri!.AbsolutePath.ShouldBe("/v27.0/222/content_publishing_limit");
    }

    private static Dictionary<string, string> Form(Meta meta, int request = 0)
        => meta.Forms[request].Split('&')
            .Select(pair => pair.Split('=', 2))
            .ToDictionary(pair => Uri.UnescapeDataString(pair[0]), pair => Uri.UnescapeDataString(pair[1].Replace('+', ' ')));

    private static string ProofOf(string token)
        => Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes("app-secret"), Encoding.UTF8.GetBytes(token)));

    [Fact]
    public async Task A_picture_goes_to_the_page_with_the_page_s_own_token_and_its_proof()
    {
        var meta = new Meta(HttpStatusCode.OK, """{"id":"900","post_id":"111_900"}""");

        var photo = await Client(meta).AddPagePhotoAsync(
            "page-token", new("https://store.test/a.jpg", "A villa above the sea.", "The pool at dusk", Published: true));

        (photo.Id, photo.PostId).ShouldBe(("900", "111_900"));
        var asked = meta.Asked.ShouldHaveSingleItem();
        asked.Method.ShouldBe(HttpMethod.Post);
        asked.RequestUri!.AbsoluteUri.ShouldBe("https://graph.facebook.com/v27.0/111/photos");
        asked.Headers.Authorization!.ToString().ShouldBe("Bearer page-token");
        Form(meta).ShouldBe(new Dictionary<string, string>
        {
            ["url"] = "https://store.test/a.jpg",
            ["caption"] = "A villa above the sea.",
            ["alt_text_custom"] = "The pool at dusk",
            ["published"] = "true",
            ["appsecret_proof"] = ProofOf("page-token"),
        });
    }

    [Fact]
    public async Task A_picture_held_for_a_post_is_temporary_and_carries_no_text()
    {
        var meta = new Meta(HttpStatusCode.OK, """{"id":"901"}""");

        var photo = await Client(meta).AddPagePhotoAsync("page-token", new("https://store.test/a.jpg", null, null, Published: false));

        photo.PostId.ShouldBeNull();
        var form = Form(meta);
        form["published"].ShouldBe("false");
        form["temporary"].ShouldBe("true");
        form.ShouldNotContainKey("caption");
        form.ShouldNotContainKey("alt_text_custom");
    }

    [Fact]
    public async Task A_page_post_attaches_its_pictures_in_order()
    {
        var meta = new Meta(HttpStatusCode.OK, """{"id":"111_950"}""");

        (await Client(meta).AddPagePostAsync("page-token", "Three views", ["900", "901"])).ShouldBe("111_950");

        meta.Asked[0].RequestUri!.AbsolutePath.ShouldBe("/v27.0/111/feed");
        var form = Form(meta);
        form["message"].ShouldBe("Three views");
        form["attached_media[0]"].ShouldBe("""{"media_fbid":"900"}""");
        form["attached_media[1]"].ShouldBe("""{"media_fbid":"901"}""");
    }

    [Fact]
    public async Task Instagram_prepares_a_picture_a_story_and_a_carousel_with_the_configured_token()
    {
        var meta = new Meta(HttpStatusCode.OK, """{"id":"700"}""");
        var client = Client(meta);

        await client.AddInstagramContainerAsync("222", new("https://store.test/a.jpg", "A caption", "The pool"));
        await client.AddInstagramContainerAsync("222", new("https://store.test/b.jpg", Story: true));
        await client.AddInstagramContainerAsync("222", new(null, "A caption", Children: ["700", "701"]));

        meta.Asked.ShouldAllBe(r => r.RequestUri!.AbsolutePath == "/v27.0/222/media" && r.Headers.Authorization!.ToString() == "Bearer the-token");
        Form(meta).ShouldBe(new Dictionary<string, string>
        {
            ["image_url"] = "https://store.test/a.jpg", ["caption"] = "A caption", ["alt_text"] = "The pool", ["appsecret_proof"] = Proof(),
        });
        Form(meta, 1)["media_type"].ShouldBe("STORIES");
        var carousel = Form(meta, 2);
        (carousel["media_type"], carousel["children"]).ShouldBe(("CAROUSEL", "700,701"));
        carousel.ShouldNotContainKey("image_url");
    }

    [Fact]
    public async Task Instagram_prepares_a_reel_with_its_cover_and_a_video_story()
    {
        var meta = new Meta(HttpStatusCode.OK, """{"id":"700"}""");
        var client = Client(meta);

        await client.AddInstagramContainerAsync("222", new(null, "A caption", VideoUrl: "https://store.test/reel.mp4", Reel: true, ThumbOffsetMs: 2500));
        await client.AddInstagramContainerAsync("222", new(null, Story: true, VideoUrl: "https://store.test/story.mp4"));

        Form(meta).ShouldBe(new Dictionary<string, string>
        {
            ["video_url"] = "https://store.test/reel.mp4", ["caption"] = "A caption", ["media_type"] = "REELS", ["thumb_offset"] = "2500",
            ["share_to_feed"] = "true", ["appsecret_proof"] = Proof(),
        }, ignoreOrder: true);
        var story = Form(meta, 1);
        (story["media_type"], story["video_url"]).ShouldBe(("STORIES", "https://store.test/story.mp4"));
        story.ShouldNotContainKey("image_url");
        story.ShouldNotContainKey("share_to_feed");
    }

    [Fact]
    public async Task A_reel_goes_to_the_page_in_three_steps_with_the_page_s_own_token()
    {
        // an upload address in the answer is never used: the Page's token only goes to Facebook's own
        var meta = new Meta(HttpStatusCode.OK, """{"video_id":"555","upload_url":"https://elsewhere.test/take","success":true,"post_id":"111_556"}""");
        var client = Client(meta);

        var videoId = await client.StartPageVideoAsync("page-token", story: false);
        await client.UploadPageVideoAsync("page-token", videoId, "https://store.test/reel.mp4?sig=1");
        var postId = await client.FinishPageVideoAsync("page-token", videoId, story: false, "A walk through the villa.");

        (videoId, postId).ShouldBe(("555", "111_556"));
        meta.Asked[0].RequestUri!.AbsoluteUri.ShouldBe("https://graph.facebook.com/v27.0/111/video_reels");
        Form(meta)["upload_phase"].ShouldBe("start");
        var upload = meta.Asked[1];
        upload.RequestUri!.AbsoluteUri.ShouldBe("https://rupload.facebook.com/video-upload/v27.0/555");
        upload.Headers.Authorization!.ToString().ShouldBe("OAuth page-token");
        upload.Headers.GetValues("file_url").ShouldBe(["https://store.test/reel.mp4?sig=1"]);
        Form(meta, 2).ShouldBe(new Dictionary<string, string>
        {
            ["upload_phase"] = "finish", ["video_id"] = "555", ["video_state"] = "PUBLISHED", ["description"] = "A walk through the villa.",
            ["appsecret_proof"] = ProofOf("page-token"),
        }, ignoreOrder: true);
    }

    [Fact]
    public async Task A_video_story_carries_no_text_and_a_video_s_address_is_made_whole()
    {
        var meta = new Meta(HttpStatusCode.OK, """{"success":true,"post_id":"777","permalink_url":"/reel/555/"}""");
        var client = Client(meta);

        (await client.FinishPageVideoAsync("page-token", "555", story: true, "Not shown on a story.")).ShouldBe("777");
        (await client.GetPageVideoLinkAsync("page-token", "555")).ShouldBe("https://www.facebook.com/reel/555/");

        meta.Asked[0].RequestUri!.AbsolutePath.ShouldBe("/v27.0/111/video_stories");
        var form = Form(meta);
        form.ShouldNotContainKey("description");
        form.ShouldNotContainKey("video_state");
    }

    [Fact]
    public async Task A_video_facebook_didn_t_take_is_a_refusal()
    {
        var meta = new Meta(HttpStatusCode.OK, """{"success":false}""");

        await Should.ThrowAsync<MetaRefusedException>(() => Client(meta).UploadPageVideoAsync("page-token", "555", "https://store.test/reel.mp4"));
    }

    [Fact]
    public async Task Instagram_publishes_a_container_and_says_where_it_stands()
    {
        (await Client(new Meta(HttpStatusCode.OK, """{"status_code":"IN_PROGRESS"}""")).GetInstagramContainerStatusAsync("700")).ShouldBe("IN_PROGRESS");

        var meta = new Meta(HttpStatusCode.OK, """{"id":"17900"}""");
        (await Client(meta).PublishInstagramContainerAsync("222", "700")).ShouldBe("17900");
        meta.Asked[0].RequestUri!.AbsolutePath.ShouldBe("/v27.0/222/media_publish");
        Form(meta)["creation_id"].ShouldBe("700");
    }

    [Fact]
    public async Task A_page_that_gives_no_token_of_its_own_cannot_be_published_to()
    {
        (await Client(new Meta(HttpStatusCode.OK, """{"access_token":"page-token","id":"111"}""")).GetPageTokenAsync()).ShouldBe("page-token");
        await Should.ThrowAsync<MetaRefusedException>(() => Client(new Meta(HttpStatusCode.OK, """{"id":"111"}""")).GetPageTokenAsync());
    }

    [Fact]
    public async Task A_refusal_keeps_what_meta_wrote_for_the_person()
    {
        var meta = new Meta(
            HttpStatusCode.BadRequest,
            """{"error":{"message":"(#100) Invalid parameter","code":100,"error_user_msg":"The image's aspect ratio isn't supported."}}""");

        var refused = await Should.ThrowAsync<MetaRefusedException>(() => Client(meta).AddInstagramContainerAsync("222", new("https://store.test/a.jpg")));

        refused.UserMessage.ShouldBe("The image's aspect ratio isn't supported.");
    }

    [Fact]
    public async Task A_refusal_carries_meta_s_code_for_the_caller_to_explain()
    {
        var meta = new Meta(
            HttpStatusCode.BadRequest,
            """{"error":{"message":"Error validating access token.","type":"OAuthException","code":190,"fbtrace_id":"A1"}}""");

        var refused = await Should.ThrowAsync<MetaRefusedException>(() => Client(meta).GetPageAsync());

        refused.Status.ShouldBe(400);
        refused.Code.ShouldBe(190);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, """{"error":{"message":"Oops","code":1}}""")]
    [InlineData(HttpStatusCode.TooManyRequests, """{"error":{"message":"Slow down","code":1}}""")]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"message":"Application request limit reached","code":4}}""")]
    [InlineData(HttpStatusCode.BadGateway, "<html>Bad gateway</html>")]
    public async Task A_failing_or_limiting_meta_is_unavailable(HttpStatusCode status, string body)
    {
        var failure = await Should.ThrowAsync<ServiceUnavailableException>(() => Client(new Meta(status, body)).GetPageAsync());

        failure.Code.ShouldBe(ErrorCodes.SocialUnavailable);
    }

    [Fact]
    public async Task A_meta_that_cannot_be_reached_is_unavailable()
    {
        var failure = await Should.ThrowAsync<ServiceUnavailableException>(
            () => Client(new Meta(HttpStatusCode.OK, "{}") { Unreachable = true }).InspectTokenAsync());

        failure.Code.ShouldBe(ErrorCodes.SocialUnavailable);
    }

    [Fact]
    public async Task An_instagram_post_s_figures_are_read_from_its_fields_and_its_insights()
    {
        // one answer serves both calls: the post's own counts, and its insights as a total or as a list of values
        var meta = new Meta(HttpStatusCode.OK, """
            {"like_count":14,"comments_count":3,"data":[
              {"name":"reach","values":[{"value":90},{"value":120}]},
              {"name":"views","total_value":{"value":300}},
              {"name":"saved","values":[{"value":5}]},
              {"name":"shares","values":[{"value":2}]}]}
            """);

        var figures = await Client(meta).GetInstagramMediaFiguresAsync("17900", story: false);

        figures.ShouldBe(new MetaPostFigures(120, 300, 14, 3, 2, 5));
        meta.Asked[0].RequestUri!.PathAndQuery.ShouldStartWith("/v27.0/17900?fields=like_count,comments_count&appsecret_proof=");
        meta.Asked[1].RequestUri!.PathAndQuery.ShouldStartWith("/v27.0/17900/insights?metric=reach,views,saved,shares&appsecret_proof=");
        // a story has no saves or shares to ask for
        var story = new Meta(HttpStatusCode.OK, "{}");
        (await Client(story).GetInstagramMediaFiguresAsync("17901", story: true)).ShouldBe(new MetaPostFigures(null, null, null, null, null, null));
        story.Asked[1].RequestUri!.PathAndQuery.ShouldContain("/insights?metric=reach,views&");
    }

    [Fact]
    public async Task A_page_post_s_figures_use_the_page_s_token_and_count_reactions_comments_and_shares()
    {
        var meta = new Meta(HttpStatusCode.OK, """
            {"shares":{"count":4},"comments":{"summary":{"total_count":6}},"reactions":{"summary":{"total_count":31}},
             "data":[{"name":"post_total_media_view_unique","values":[{"value":410}]}]}
            """);

        var figures = await Client(meta).GetPagePostFiguresAsync("page-token", "111_950");

        // what Meta doesn't give stays unknown, never zero
        figures.ShouldBe(new MetaPostFigures(410, null, 31, 6, 4, null));
        meta.Asked.ShouldAllBe(r => r.Headers.Authorization!.Parameter == "page-token");
        meta.Asked[0].RequestUri!.Query.ShouldContain($"appsecret_proof={ProofOf("page-token")}");
        // Facebook's "impressions" names were retired in 2025: its viewers and views are asked for instead
        meta.Asked[1].RequestUri!.PathAndQuery.ShouldStartWith("/v27.0/111_950/insights?metric=post_total_media_view_unique,post_media_view&appsecret_proof=");
    }

    [Fact]
    public async Task One_figure_meta_no_longer_knows_never_costs_the_others()
    {
        const string unknown = """{"error":{"message":"(#100) The value must be a valid insights metric","type":"OAuthException","code":100}}""";
        var meta = new Meta(HttpStatusCode.OK, """{"like_count":14,"comments_count":3,"data":[{"name":"reach","values":[{"value":120}]}]}""");
        meta.Otherwise.Add(("metric=reach,views,saved,shares", HttpStatusCode.BadRequest, unknown));
        meta.Otherwise.Add(("metric=views&", HttpStatusCode.BadRequest, unknown));

        var figures = await Client(meta).GetInstagramMediaFiguresAsync("17900", story: false);

        // asked together and refused, then each alone: what Meta still has is kept
        figures.Reach.ShouldBe(120);
        figures.Views.ShouldBeNull();
        meta.Asked.Count.ShouldBe(6);

        // a refusal that isn't about a figure's name (a missing permission) is not asked again four times
        var noPermission = new Meta(HttpStatusCode.OK, """{"like_count":14,"comments_count":3}""");
        noPermission.Otherwise.Add(("/insights", HttpStatusCode.Forbidden, """{"error":{"message":"(#10) Not enough permission","code":10}}"""));
        (await Client(noPermission).GetInstagramMediaFiguresAsync("17900", story: false)).ShouldBe(new MetaPostFigures(null, null, 14, 3, null, null));
        noPermission.Asked.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Asking_whether_meta_gives_a_figure_tells_an_answer_from_nothing_and_from_a_refusal()
    {
        var probe = new SocialMetricProbe(SocialMetricLevel.InstagramAccount, "reach", "period=day&metric_type=total_value");
        var gives = new Meta(HttpStatusCode.OK, """{"data":[{"name":"reach","total_value":{"value":90}}]}""");
        (await Client(gives).AskMetricAsync("222", probe)).ShouldBe(new SocialMetricAnswer(SocialMetricStatus.Answers));
        gives.Asked[0].RequestUri!.PathAndQuery.ShouldStartWith($"/v27.0/222/insights?metric=reach&period=day&metric_type=total_value&appsecret_proof={Proof()}");

        (await Client(new Meta(HttpStatusCode.OK, """{"data":[]}""")).AskMetricAsync("222", probe)).Status.ShouldBe(SocialMetricStatus.Empty);

        var refuses = new Meta(HttpStatusCode.BadRequest, """{"error":{"message":"(#10) Application does not have permission for this action","code":10}}""");
        var reel = new SocialMetricProbe(SocialMetricLevel.FacebookReel, "fb_reels_total_plays", Edge: "video_insights");
        (await Client(refuses).AskMetricAsync("950", reel, "page-token")).ShouldBe(
            new SocialMetricAnswer(SocialMetricStatus.Refused, "(#10) Application does not have permission for this action (Meta's code 10)"));
        // the Page's own figures are asked with the Page's own token
        refuses.Asked[0].Headers.Authorization!.Parameter.ShouldBe("page-token");
        refuses.Asked[0].RequestUri!.PathAndQuery.ShouldStartWith($"/v27.0/950/video_insights?metric=fb_reels_total_plays&appsecret_proof={ProofOf("page-token")}");

        // a Meta that can't be reached is no answer at all
        await Should.ThrowAsync<ServiceUnavailableException>(() => Client(new Meta(HttpStatusCode.OK, "{}") { Unreachable = true }).AskMetricAsync("222", probe));
    }

    [Fact]
    public async Task An_account_s_followers_and_reach_are_read()
    {
        var page = new Meta(HttpStatusCode.OK, """
            {"followers_count":1500,"fan_count":1400,"data":[
            {"name":"page_total_media_view_unique","values":[{"value":700},{"value":800}]},{"name":"page_media_view","values":[{"value":2100}]}]}
            """);
        (await Client(page).GetPageFiguresAsync("page-token")).ShouldBe(new MetaAccountFigures(1500, 800, 2100));
        page.Asked[1].RequestUri!.PathAndQuery.ShouldStartWith("/v27.0/111/insights?metric=page_total_media_view_unique,page_media_view&period=day&appsecret_proof=");

        var instagram = new Meta(HttpStatusCode.OK, """
            {"followers_count":2400,"data":[{"name":"reach","total_value":{"value":1900}},{"name":"views","total_value":{"value":5200}}]}
            """);
        (await Client(instagram).GetInstagramAccountFiguresAsync("222")).ShouldBe(new MetaAccountFigures(2400, 1900, 5200));
        instagram.Asked[1].RequestUri!.PathAndQuery.ShouldStartWith("/v27.0/222/insights?metric=reach,views&period=day&metric_type=total_value&appsecret_proof=");
        instagram.Asked[0].RequestUri!.PathAndQuery.ShouldStartWith("/v27.0/222?fields=followers_count&appsecret_proof=");
    }

    [Fact]
    public async Task A_post_meta_no_longer_has_is_refused_for_the_reader_to_skip()
    {
        var gone = new Meta(HttpStatusCode.BadRequest, """{"error":{"message":"Object does not exist","type":"GraphMethodException","code":100}}""");

        await Should.ThrowAsync<MetaRefusedException>(() => Client(gone).GetInstagramMediaFiguresAsync("17900", story: false));
    }
}
