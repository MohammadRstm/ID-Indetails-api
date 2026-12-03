using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Portal;
using ID_Indetails.api.DTO.Response.Projects;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Company.Abstraction;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// Campaigns, the ideas list, and bringing a project's pictures into the library
/// (docs/social-media.md, "Campaigns" and "Project pictures").
/// </summary>
public class SocialCampaignsTests : IClassFixture<SocialPublishingApiFactory>
{
    private const string Campaigns = "/api/social/campaigns";
    private const string Posts = "/api/social/posts";

    private readonly SocialPublishingApiFactory _api;
    private readonly AuthTestSteps _steps;
    private readonly SocialTestSteps _social;

    public SocialCampaignsTests(SocialPublishingApiFactory api)
    {
        _api = api;
        _steps = new AuthTestSteps(api);
        _social = new SocialTestSteps(api, _steps);
        ((MemoryCache)api.Services.GetRequiredService<IMemoryCache>()).Clear();
        api.Meta.Reset();
    }

    private HttpClient Client => _steps.Client;

    private async Task<T> OkAsync<T>(Task<HttpResponseMessage> call)
    {
        var response = await call;
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<T>();
    }

    private async Task<long> FacebookAsync(AuthResponse superAdmin)
        => (await OkAsync<SocialConnectionResponse>(Client.PostEmptyAsync("/api/social/connection/check", superAdmin.AccessToken)))
            .Accounts.Single(a => a is { Platform: SocialPlatform.Facebook, Status: SocialAccountStatus.Ok }).Id;

    private Task<SocialPostResponse> DraftAsync(AuthResponse who, string caption, long account, long? campaignId = null)
        => OkAsync<SocialPostResponse>(Client.PostJsonAsync(Posts, new
        {
            caption,
            media = Array.Empty<object>(),
            targets = new object[] { new { accountId = account, placement = "feed" } },
            campaignId,
        }, who.AccessToken));

    [Fact]
    public async Task A_campaign_gathers_its_posts_and_lets_them_go_when_it_is_removed()
    {
        var (superAdmin, staff) = await _social.PeopleAsync();
        var facebook = await FacebookAsync(superAdmin);
        var name = "Villa Rizk " + Guid.NewGuid().ToString("N")[..6];

        var campaign = await OkAsync<SocialCampaignResponse>(Client.PostJsonAsync(Campaigns, new { name = $"  {name}  ", brief = "Three posts on the villa: the pool, the stair, the concept." }, staff.AccessToken));

        (campaign.Name, campaign.Brief, campaign.ByProton).ShouldBe((name, "Three posts on the villa: the pool, the stair, the concept.", false));
        campaign.CreatedBy!.Id.ShouldBe(staff.User.Id);
        campaign.Posts.ShouldBeEmpty();

        var first = await DraftAsync(staff, "The pool.", facebook, campaign.Id);
        first.Campaign.ShouldBe(new SocialPostCampaignResponse(campaign.Id, name));
        var second = await DraftAsync(staff, "The stair.", facebook, campaign.Id);
        var outside = await DraftAsync(staff, "Something else.", facebook);
        outside.Campaign.ShouldBeNull();
        // the one with a time comes first; saving a post's text never takes it out of its campaign
        await OkAsync<SocialPostResponse>(Client.PostJsonAsync($"{Posts}/{second.Id}/schedule", new { scheduledAt = DateTime.UtcNow.AddDays(2) }, superAdmin.AccessToken));
        (await OkAsync<SocialPostResponse>(Client.PutJsonAsync($"{Posts}/{first.Id}", new
        {
            caption = "The pool at dusk.", media = Array.Empty<object>(), targets = new object[] { new { accountId = facebook, placement = "feed" } },
        }, staff.AccessToken))).Campaign!.Id.ShouldBe(campaign.Id);

        var full = await OkAsync<SocialCampaignResponse>(Client.GetAsync($"{Campaigns}/{campaign.Id}", staff.AccessToken));
        full.Posts.Select(p => p.Id).ShouldBe([second.Id, first.Id]);
        var listed = (await OkAsync<SocialCampaignsResponse>(Client.GetAsync(Campaigns, staff.AccessToken))).Items.Single(c => c.Id == campaign.Id);
        (listed.Posts, listed.Drafts, listed.Waiting, listed.Out).ShouldBe((2, 1, 1, 0));
        (await OkAsync<SocialPostsResponse>(Client.GetAsync($"{Posts}?campaignId={campaign.Id}", staff.AccessToken))).Items.Select(p => p.Id)
            .ShouldBe([first.Id, second.Id], ignoreOrder: true);

        // a post is put in a campaign, or taken out, on its own
        (await OkAsync<SocialPostResponse>(Client.PutJsonAsync($"{Posts}/{outside.Id}/campaign", new { campaignId = campaign.Id }, staff.AccessToken))).Campaign!.Id.ShouldBe(campaign.Id);
        (await OkAsync<SocialPostResponse>(Client.PutJsonAsync($"{Posts}/{outside.Id}/campaign", new { campaignId = (long?)null }, staff.AccessToken))).Campaign.ShouldBeNull();
        await (await Client.PutJsonAsync($"{Posts}/{outside.Id}/campaign", new { campaignId = 987_654_321 }, staff.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);

        var renamed = await OkAsync<SocialCampaignResponse>(Client.PutJsonAsync($"{Campaigns}/{campaign.Id}", new { name = name + " (spring)", brief = " " }, staff.AccessToken));
        (renamed.Name, renamed.Brief).ShouldBe((name + " (spring)", null));

        ((int)(await Client.DeleteAsync($"{Campaigns}/{campaign.Id}", staff.AccessToken)).StatusCode).ShouldBe(204);
        await (await Client.GetAsync($"{Campaigns}/{campaign.Id}", staff.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);
        // its posts stay, as posts of no campaign
        var kept = await OkAsync<SocialPostResponse>(Client.GetAsync($"{Posts}/{first.Id}", staff.AccessToken));
        (kept.Caption, kept.Campaign).ShouldBe(("The pool at dusk.", null));
    }

    [Fact]
    public async Task What_a_campaign_holds_is_checked_and_only_those_who_draft_change_one()
    {
        var (superAdmin, staff) = await _social.PeopleAsync();
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var campaign = await OkAsync<SocialCampaignResponse>(Client.PostJsonAsync(Campaigns, new { name = "Open house" }, staff.AccessToken));

        (await (await Client.PostJsonAsync(Campaigns, new { name = " " }, staff.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed)).Errors!.Keys.ShouldBe(["name"]);
        await (await Client.PostJsonAsync(Campaigns, new { name = new string('x', 151) }, staff.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.PostJsonAsync(Campaigns, new { name = "About nothing", websiteProjectId = 987_654_321 }, staff.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        // social media's own staff don't see Design, so they can't name one of its projects
        var project = await ProjectAsync(superAdmin);
        (await (await Client.PostJsonAsync(Campaigns, new { name = "A design project", projectId = project.Id }, staff.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed)).Errors!.Keys.ShouldBe(["projectId"]);

        // whoever sees the project names it; to anyone else the campaign is about nothing in particular, and stays about it
        var about = await OkAsync<SocialCampaignResponse>(Client.PutJsonAsync($"{Campaigns}/{campaign.Id}", new { name = "Open house", projectId = project.Id }, superAdmin.AccessToken));
        about.Project.ShouldBe(new SocialCampaignProjectResponse(project.Id, project.Title));
        var byStaff = await OkAsync<SocialCampaignResponse>(Client.PutJsonAsync($"{Campaigns}/{campaign.Id}", new { name = "Open house in May" }, staff.AccessToken));
        byStaff.Project.ShouldBeNull();
        (await OkAsync<SocialCampaignResponse>(Client.GetAsync($"{Campaigns}/{campaign.Id}", superAdmin.AccessToken))).Project!.Id.ShouldBe(project.Id);

        await (await Client.GetAsync(Campaigns)).ShouldFailWithAsync(401, ErrorCodes.Unauthenticated);
        await (await Client.GetAsync(Campaigns, designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.GetAsync("/api/social/ideas", designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await GrantAsync(superAdmin, designAdmin, PermissionCodes.SocialView);
        (await OkAsync<SocialCampaignsResponse>(Client.GetAsync(Campaigns, designAdmin.AccessToken))).CanManage.ShouldBeFalse();
        await (await Client.PostJsonAsync(Campaigns, new { name = "Mine" }, designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.PutJsonAsync($"{Campaigns}/{campaign.Id}", new { name = "Theirs" }, designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.DeleteAsync($"{Campaigns}/{campaign.Id}", designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task The_ideas_name_the_company_holidays_coming_up()
    {
        var (_, staff) = await _social.PeopleAsync();
        var day = _api.Services.GetRequiredService<IClock>().CompanyToday.AddDays(10 + Random.Shared.Next(0, 30));
        await using (var db = _api.Database.CreateContext())
        {
            if (!await db.CompanyHolidayDays.AnyAsync(d => d.Day == day))
            {
                db.CompanyHolidays.Add(new CompanyHoliday { Name = "Founders' day", CreatedAt = DateTime.UtcNow, Days = [new CompanyHolidayDay { Day = day }] });
                await db.SaveChangesAsync();
            }
        }

        _api.Services.GetRequiredService<IHolidayCalendar>().Forget();

        var ideas = await OkAsync<SocialIdeasResponse>(Client.GetAsync("/api/social/ideas", staff.AccessToken));

        ideas.Holidays.ShouldContain(h => h.Day == day);
        ideas.Holidays.Select(h => h.Day).ShouldBeInOrder();
        ideas.WebsiteProjects.Count.ShouldBeLessThanOrEqualTo(8);
    }

    [Fact]
    public async Task A_project_s_pictures_are_brought_in_by_someone_who_may_open_its_files()
    {
        var (superAdmin, staff) = await _social.PeopleAsync();
        var project = await ProjectAsync(superAdmin);
        var picture = await ProjectFileAsync(superAdmin, project.Id, "facade.jpg", SocialTestSteps.Jpeg(2400, 1600));
        var drawing = await ProjectFileAsync(superAdmin, project.Id, "plan.pdf", "%PDF-1.4\n%not a real plan\n"u8.ToArray());
        var list = $"/api/social/assets/project-pictures/{project.Id}";

        var offered = await OkAsync<ProjectPicturesResponse>(Client.GetAsync(list, superAdmin.AccessToken));

        offered.Pictures.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            p => p.ItemId.ShouldBe(picture),
            p => p.FileName.ShouldBe("facade.jpg"),
            p => p.InLibrary.ShouldBeFalse());
        offered.Others.ShouldBe(1);

        // social media's own staff don't open Design's projects, so they can't look at this one's files or take from them
        await (await Client.GetAsync(list, staff.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.PostJsonAsync("/api/social/assets/project-pictures/import", new { projectId = project.Id, itemIds = new[] { picture } }, staff.AccessToken))
            .ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        // and a drawing isn't a picture
        await (await Client.PostJsonAsync("/api/social/assets/project-pictures/import", new { projectId = project.Id, itemIds = new[] { drawing } }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);

        var added = await OkAsync<List<SocialAssetResponse>>(
            Client.PostJsonAsync("/api/social/assets/project-pictures/import", new { projectId = project.Id, itemIds = new[] { picture } }, superAdmin.AccessToken));
        var asset = added.ShouldHaveSingleItem();
        (asset.Source, asset.Name, asset.Status).ShouldBe((SocialAssetSource.Project, "facade", SocialAssetStatus.Processing));
        await _social.PrepareAllAsync();
        var ready = (await OkAsync<SocialAssetDetailResponse>(Client.GetAsync($"/api/social/assets/{asset.Id}", staff.AccessToken))).Asset;
        (ready.Status, ready.Width, ready.Height).ShouldBe((SocialAssetStatus.Ready, 2400, 1600));

        // once in the library it isn't brought in twice
        (await OkAsync<List<SocialAssetResponse>>(
            Client.PostJsonAsync("/api/social/assets/project-pictures/import", new { projectId = project.Id, itemIds = new[] { picture } }, superAdmin.AccessToken))).ShouldBeEmpty();
        (await OkAsync<ProjectPicturesResponse>(Client.GetAsync(list, superAdmin.AccessToken))).Pictures.Single().InLibrary.ShouldBeTrue();
    }

    private async Task<ProjectResponse> ProjectAsync(AuthResponse staff)
    {
        var response = await Client.PostJsonAsync(
            "/api/projects", new { title = "Project " + Guid.NewGuid().ToString("N")[..8], domainCode = DomainCodes.Design, billingType = "internal" }, staff.AccessToken);
        ((int)response.StatusCode).ShouldBe(201, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<ProjectResponse>();
    }

    /// <summary>Adds a file to a Design project's files, as its page does, and returns its item id.</summary>
    private async Task<long> ProjectFileAsync(AuthResponse staff, long projectId, string fileName, byte[] bytes)
    {
        var files = $"/api/projects/{projectId}/files";
        var started = await OkAsync<PortalUploadStartedResponse>(Client.PostJsonAsync(
            $"{files}/uploads", new { clientToken = Guid.NewGuid().ToString(), section = "presentation", fileName, size = bytes.Length }, staff.AccessToken));
        var links = await OkAsync<PortalPartLinksResponse>(Client.PostJsonAsync($"{files}/uploads/{started.UploadId}/parts", new { partNumbers = new[] { 1 } }, staff.AccessToken));
        (await Client.PutAsync(links.Parts.Single().Url, new ByteArrayContent(bytes))).IsSuccessStatusCode.ShouldBeTrue();
        return (await OkAsync<ProjectFileUploadCompletedResponse>(Client.PostEmptyAsync($"{files}/uploads/{started.UploadId}/complete", staff.AccessToken))).Item!.Id;
    }

    private async Task GrantAsync(AuthResponse superAdmin, AuthResponse person, string permission)
    {
        var grant = await Client.PutJsonAsync(
            $"/api/users/{person.User.Id}/permissions",
            new { changes = new[] { new { code = permission, action = "grant", reason = "Integration test" } } },
            superAdmin.AccessToken);
        grant.IsSuccessStatusCode.ShouldBeTrue(await grant.Content.ReadAsStringAsync());
    }
}
