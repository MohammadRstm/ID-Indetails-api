using System.Net;
using System.Security.Cryptography;
using System.Text;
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
        public List<HttpRequestMessage> Asked { get; } = [];

        public bool Unreachable { get; init; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request);
            return Unreachable
                ? throw new HttpRequestException("No route to host.")
                : Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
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
}
