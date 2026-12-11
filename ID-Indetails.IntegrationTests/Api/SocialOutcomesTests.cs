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
    private const string Enquiries = "/api/social/enquiries";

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

    [Fact]
    public async Task A_message_from_the_contact_form_is_kept_with_the_link_it_arrived_by_and_followed_to_a_client()
    {
        var (superAdmin, staff) = await _social.PeopleAsync();
        var campaign = await CampaignAsync(staff.AccessToken);
        (await Client.PutJsonAsync("/api/company/contact-email", new { email = AuthTestSteps.NewEmail("studio") }, superAdmin.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
        var name = $"Nadine {Guid.NewGuid():N}"[..20];
        var other = $"Karim {Guid.NewGuid():N}"[..20];
        object Message(string from, object? source, object? medium, object? tag, string website = "") => new
        {
            name = from, email = "nadine@example.com", phone = "+961 70 123 456", message = "We'd like a villa in Batroun, on a slope above the sea.",
            website, source, medium, campaign = tag,
        };

        // by Hourline's own link, by a link with tags nobody should keep, and by a robot
        ((int)(await Client.PostJsonAsync("/api/public/website/contact-messages", Message(name, "Instagram", "social", $"hl-c{campaign.Id}"))).StatusCode).ShouldBe(202);
        ((int)(await Client.PostJsonAsync("/api/public/website/contact-messages", Message(other, "<script>alert(1)</script>", new string('m', 300), "spring sale"))).StatusCode).ShouldBe(202);
        ((int)(await Client.PostJsonAsync("/api/public/website/contact-messages", Message($"Robot {name}", "instagram", "social", "hl-bio", "http://spam.example"))).StatusCode).ShouldBe(202);

        var found = await OkAsync<SocialEnquiriesResponse>(Client.GetAsync($"{Enquiries}?search={name}", staff.AccessToken));
        var row = found.Items.ShouldHaveSingleItem();
        (row.Name, row.Email, row.Phone, row.Source, row.Platform, row.Paid, row.CampaignId, row.CampaignName, row.Status, row.ClientId)
            .ShouldBe((name, "nadine@example.com", "+961 70 123 456", "instagram", SocialPlatform.Instagram, false, campaign.Id, campaign.Name, SocialLeadStatus.New, null));
        found.NewCount.ShouldBeGreaterThanOrEqualTo(1);

        // a tag that isn't a plain one is dropped, and the message is kept all the same
        var plain = (await OkAsync<SocialEnquiriesResponse>(Client.GetAsync($"{Enquiries}?search={other}&status=new", staff.AccessToken))).Items.ShouldHaveSingleItem();
        (plain.Source, plain.Platform, plain.CampaignId).ShouldBe((null, null, null));

        var enquiry = await OkAsync<SocialEnquiryResponse>(Client.GetAsync($"{Enquiries}/{row.Id}", staff.AccessToken));
        enquiry.Message.ShouldBe("We'd like a villa in Batroun, on a slope above the sea.");
        enquiry.DeletedOn.ShouldNotBeNull();

        var client = await OkAsync<ID_Indetails.api.DTO.Response.Clients.ClientResponse>(Client.PostJsonAsync("/api/clients", new
        {
            name,
            domainCode = DomainCodes.Design,
            organisation = $"Enquiry {Guid.NewGuid():N}"[..20],
            label = "Client",
            contacts = new[] { new { kind = "email", value = AuthTestSteps.NewEmail("enquiry"), isWhatsapp = false } },
        }, superAdmin.AccessToken));
        await (await Client.PatchJsonAsync($"{Enquiries}/{row.Id}", new { status = "became_client" }, staff.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.PatchJsonAsync($"{Enquiries}/{row.Id}", new { status = "became_client", clientId = 987654321 }, staff.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.PatchJsonAsync($"{Enquiries}/{row.Id}", new { status = "contacted", clientId = client.Id }, staff.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        var marked = await OkAsync<SocialEnquiryResponse>(Client.PatchJsonAsync($"{Enquiries}/{row.Id}", new { status = "became_client", clientId = client.Id, note = " Met on site " }, staff.AccessToken));
        (marked.Status, marked.ClientId, marked.Note, marked.DeletedOn).ShouldBe((SocialLeadStatus.BecameClient, client.Id, "Met on site", null));
        marked.HandledBy.ShouldNotBeNullOrWhiteSpace();
        // the client it became found the company on the platform the link named
        (await OkAsync<ID_Indetails.api.DTO.Response.Clients.ClientResponse>(Client.GetAsync($"/api/clients/{client.Id}", superAdmin.AccessToken))).Source.ShouldBe(ClientSource.Instagram);

        (await Client.GetAsync($"{Enquiries}/987654321", staff.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        await (await Client.GetAsync($"{Enquiries}?pageSize=500", staff.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.GetAsync(Enquiries)).ShouldFailWithAsync(401, ErrorCodes.Unauthenticated);
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        (await Client.GetAsync(Enquiries, designAdmin.AccessToken)).StatusCode.ShouldBeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
        (await Client.GetAsync($"{Enquiries}/{row.Id}", designAdmin.AccessToken)).StatusCode.ShouldBeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
        (await Client.PatchJsonAsync($"{Enquiries}/{row.Id}", new { status = "contacted" }, designAdmin.AccessToken)).StatusCode.ShouldBeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task An_enquiry_no_client_came_of_is_deleted_after_twelve_months()
    {
        var (superAdmin, _) = await _social.PeopleAsync();
        var client = await OkAsync<ID_Indetails.api.DTO.Response.Clients.ClientResponse>(Client.PostJsonAsync("/api/clients", new
        {
            name = $"Kept {Guid.NewGuid():N}"[..20],
            domainCode = DomainCodes.Design,
            label = "Client",
            contacts = new[] { new { kind = "email", value = AuthTestSteps.NewEmail("kept"), isWhatsapp = false } },
        }, superAdmin.AccessToken));
        var tag = $"t{Guid.NewGuid():N}"[..20];
        ID_Indetails.api.Models.WebsiteEnquiry Enquiry(int monthsAgo, long? clientId) => new()
        {
            Name = tag, Email = "old@example.com", Message = "An enquiry from a while ago.", ReceivedAt = DateTime.UtcNow.AddMonths(-monthsAgo).AddDays(-1),
            Status = clientId is null ? SocialLeadStatus.Contacted : SocialLeadStatus.BecameClient, ClientId = clientId,
        };
        using (var scope = _api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdIndetailsDbContext>();
            db.WebsiteEnquiries.AddRange(Enquiry(12, null), Enquiry(11, null), Enquiry(30, client.Id));
            await db.SaveChangesAsync();
        }

        using (var scope = _api.Services.CreateScope())
        {
            (await scope.ServiceProvider.GetRequiredService<ISocialEnquiriesService>().DeleteExpiredAsync()).ShouldBeGreaterThanOrEqualTo(1);
            var left = await scope.ServiceProvider.GetRequiredService<IdIndetailsDbContext>().WebsiteEnquiries.AsNoTracking().Where(e => e.Name == tag).ToListAsync();
            // the one within its year and the one a client came of stay
            left.Count.ShouldBe(2);
            left.ShouldContain(e => e.ClientId == client.Id);
            left.ShouldContain(e => e.ClientId == null && e.ReceivedAt > DateTime.UtcNow.AddMonths(-12));
        }
    }

    [Fact]
    public async Task The_funnel_sets_a_campaigns_visits_enquiries_and_clients_side_by_side_and_gives_revenue_only_to_those_who_see_money()
    {
        const string Outcomes = "/api/social/analytics/outcomes";
        var (superAdmin, staff) = await _social.PeopleAsync();
        var campaign = await CampaignAsync(staff.AccessToken);
        var tag = SocialLinkRules.CampaignTag(campaign.Id);
        var client = await OkAsync<ID_Indetails.api.DTO.Response.Clients.ClientResponse>(Client.PostJsonAsync("/api/clients", new
        {
            name = $"Funnel {Guid.NewGuid():N}"[..20],
            domainCode = DomainCodes.Design,
            label = "Client",
            contacts = new[] { new { kind = "email", value = AuthTestSteps.NewEmail("funnel"), isWhatsapp = false } },
        }, superAdmin.AccessToken));
        (await Client.PostJsonAsync("/api/projects", new
        {
            title = "Project " + Guid.NewGuid().ToString("N")[..8], domainCode = DomainCodes.Design, clientId = client.Id, revenue = 5000m,
        }, superAdmin.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.Created);

        using (var scope = _api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdIndetailsDbContext>();
            var today = scope.ServiceProvider.GetRequiredService<IClock>().CompanyToday;
            ID_Indetails.api.Models.SocialLinkVisit Visit(string source, int sessions, int sends, int daysAgo = 1) => new()
            {
                Day = today.AddDays(-daysAgo), Source = source, Medium = "social", Campaign = tag, Sessions = sessions, Visitors = sessions - 1, ContactSends = sends, ReadAt = DateTime.UtcNow,
            };
            ID_Indetails.api.Models.WebsiteEnquiry Enquiry(string source, long? clientId, int daysAgo = 1) => new()
            {
                Name = "Funnel", Email = "funnel@example.com", Message = "A villa above the sea.", Source = source, Medium = "social", Campaign = tag,
                ReceivedAt = DateTime.UtcNow.AddDays(-daysAgo), Status = clientId is null ? SocialLeadStatus.New : SocialLeadStatus.BecameClient, ClientId = clientId,
            };
            // the last of each is outside the span asked for
            db.SocialLinkVisits.AddRange(Visit("instagram", 40, 2), Visit("facebook", 10, 1), Visit("instagram", 500, 50, daysAgo: 200));
            db.WebsiteEnquiries.AddRange(Enquiry("instagram", client.Id), Enquiry("instagram", null), Enquiry("facebook", null), Enquiry("instagram", null, daysAgo: 200));
            await db.SaveChangesAsync();
        }

        var seen = await OkAsync<SocialOutcomesResponse>(Client.GetAsync(Outcomes, superAdmin.AccessToken));
        seen.SeesRevenue.ShouldBeTrue();
        seen.VisitsReadAt.ShouldNotBeNull();
        var line = seen.Lines.Single(l => l.CampaignId == campaign.Id);
        (line.Name, line.BioLink, line.PostsOut, line.Sessions, line.Visitors, line.ContactSends, line.Enquiries, line.Clients, line.AgreedRevenue)
            .ShouldBe((campaign.Name, false, 0, 50, 48, 3, 3, 1, 5000m));

        // one platform's visits and enquiries only
        var facebook = (await OkAsync<SocialOutcomesResponse>(Client.GetAsync($"{Outcomes}?platform=facebook", superAdmin.AccessToken))).Lines.Single(l => l.CampaignId == campaign.Id);
        (facebook.Sessions, facebook.Enquiries, facebook.Clients, facebook.AgreedRevenue).ShouldBe((10, 1, 0, 0m));

        // social media's staff see the same steps and no money
        var plain = await OkAsync<SocialOutcomesResponse>(Client.GetAsync(Outcomes, staff.AccessToken));
        plain.SeesRevenue.ShouldBeFalse();
        var mine = plain.Lines.Single(l => l.CampaignId == campaign.Id);
        (mine.Sessions, mine.Enquiries, mine.Clients, mine.AgreedRevenue).ShouldBe((50, 3, 1, null));
        plain.Total.AgreedRevenue.ShouldBeNull();

        await (await Client.GetAsync(Outcomes)).ShouldFailWithAsync(401, ErrorCodes.Unauthenticated);
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        (await Client.GetAsync(Outcomes, designAdmin.AccessToken)).StatusCode.ShouldBeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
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
