using System.Net;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Data;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.GoogleAnalytics.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// What social media led to outside the platforms (docs/social-media.md, "Business outcomes"). The visits table is
/// shared with every test class, so each test follows the rows of a campaign it made itself.
/// </summary>
public class SocialOutcomesTests : IClassFixture<SocialPublishingApiFactory>
{
    private const string Links = "/api/social/links";

    private readonly SocialPublishingApiFactory _api;
    private readonly AuthTestSteps _steps;
    private readonly SocialTestSteps _social;

    public SocialOutcomesTests(SocialPublishingApiFactory api)
    {
        _api = api;
        _steps = new AuthTestSteps(api);
        _social = new SocialTestSteps(api, _steps);
        api.Analytics.Reset();
    }

    private HttpClient Client => _steps.Client;

    private async Task<T> OkAsync<T>(Task<HttpResponseMessage> call)
    {
        var response = await call;
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<T>();
    }

    private Task<SocialCampaignResponse> CampaignAsync(string token)
        => OkAsync<SocialCampaignResponse>(Client.PostJsonAsync("/api/social/campaigns", new { name = $"Outcomes {Guid.NewGuid():N}" }, token));

    [Fact]
    public async Task A_link_to_the_website_is_tagged_for_each_platform_and_only_ever_points_at_the_website()
    {
        var (superAdmin, staff) = await _social.PeopleAsync();
        var origin = _api.Services.GetRequiredService<IOptions<WebsiteOptions>>().Value.Origin;
        var campaign = await CampaignAsync(staff.AccessToken);

        var forCampaign = await OkAsync<SocialTaggedLinksResponse>(Client.GetAsync($"{Links}?campaignId={campaign.Id}&path=/projects", staff.AccessToken));
        (forCampaign.CampaignId, forCampaign.CampaignName, forCampaign.Path, forCampaign.Tag).ShouldBe((campaign.Id, campaign.Name, "/projects", $"hl-c{campaign.Id}"));
        forCampaign.Links.Count.ShouldBe(4);
        forCampaign.Links.Single(l => l is { Platform: SocialPlatform.Instagram, Paid: false }).Url
            .ShouldBe($"{origin}/projects?utm_source=instagram&utm_medium=social&utm_campaign=hl-c{campaign.Id}");
        forCampaign.Links.Single(l => l is { Platform: SocialPlatform.Facebook, Paid: true }).Url
            .ShouldBe($"{origin}/projects?utm_source=facebook&utm_medium=paid_social&utm_campaign=hl-c{campaign.Id}");

        // with no campaign it is the link for the bio, to the home page
        var bio = await OkAsync<SocialTaggedLinksResponse>(Client.GetAsync(Links, staff.AccessToken));
        (bio.CampaignId, bio.Path, bio.Tag).ShouldBe((null, "/", SocialLinkRules.Bio));
        bio.Links.ShouldAllBe(l => l.Url.StartsWith($"{origin}/?utm_source=") && l.Url.EndsWith("utm_campaign=hl-bio"));

        (await Client.GetAsync($"{Links}?campaignId=987654321", staff.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        foreach (var path in new[] { "//evil.example", "https%3A%2F%2Fevil.example", "/a%3Fb=1", "projects" })
        {
            await (await Client.GetAsync($"{Links}?path={path}", staff.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        }

        await (await Client.GetAsync(Links)).ShouldFailWithAsync(401, ErrorCodes.Unauthenticated);
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        (await Client.GetAsync(Links, designAdmin.AccessToken)).StatusCode.ShouldBeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_visits_of_the_tagged_links_are_kept_by_day_and_read_again_in_place()
    {
        var (_, staff) = await _social.PeopleAsync();
        var campaign = await CampaignAsync(staff.AccessToken);
        var tag = SocialLinkRules.CampaignTag(campaign.Id);
        DateOnly today;
        using (var scope = _api.Services.CreateScope())
        {
            today = scope.ServiceProvider.GetRequiredService<IClock>().CompanyToday;
        }

        _api.Analytics.Tagged.AddRange(
        [
            new AnalyticsTaggedVisits(today.AddDays(-1), "instagram", "social", tag, 40, 31, 2),
            // the same tag spelled another way is the same row
            new AnalyticsTaggedVisits(today.AddDays(-1), "Instagram", "Social", tag.ToUpperInvariant(), 2, 2, 0),
            new AnalyticsTaggedVisits(today.AddDays(-1), "facebook", "paid_social", tag, 9, 8, 1),
            // a tag Hourline didn't write, a platform it doesn't tag, and a day outside the days read
            new AnalyticsTaggedVisits(today.AddDays(-1), "instagram", "social", "hl-newsletter", 5, 5, 0),
            new AnalyticsTaggedVisits(today.AddDays(-1), "tiktok", "social", tag, 5, 5, 0),
            new AnalyticsTaggedVisits(today.AddDays(-30), "instagram", "social", tag, 5, 5, 0),
        ]);
        await ReadAsync();

        var kept = await RowsAsync(tag);
        kept.Select(v => (v.Day, v.Source, v.Medium, v.Sessions, v.Visitors, v.ContactSends)).OrderBy(v => v.Source).ShouldBe(
        [
            (today.AddDays(-1), "facebook", "paid_social", 9, 8, 1),
            (today.AddDays(-1), "instagram", "social", 42, 33, 2),
        ]);

        // Google added to the day and dropped a row: the next reading holds what Google holds now
        _api.Analytics.Tagged.Clear();
        _api.Analytics.Tagged.Add(new AnalyticsTaggedVisits(today.AddDays(-1), "instagram", "social", tag, 50, 37, 3));
        await ReadAsync();
        var again = await RowsAsync(tag);
        again.Select(v => (v.Source, v.Sessions, v.Visitors, v.ContactSends)).ShouldBe([("instagram", 50, 37, 3)]);
        again.Single().Id.ShouldBe(kept.Single(v => v.Source == "instagram").Id);

        // Google failing keeps what was read
        _api.Analytics.Down = true;
        await Should.ThrowAsync<Exception>(ReadAsync);
        (await RowsAsync(tag)).Count.ShouldBe(1);
    }

    private async Task ReadAsync()
    {
        using var scope = _api.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ISocialLinkVisitsReader>().ReadAsync();
    }

    private async Task<List<ID_Indetails.api.Models.SocialLinkVisit>> RowsAsync(string tag)
    {
        using var scope = _api.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IdIndetailsDbContext>().SocialLinkVisits.AsNoTracking().Where(v => v.Campaign == tag).ToListAsync();
    }
}
