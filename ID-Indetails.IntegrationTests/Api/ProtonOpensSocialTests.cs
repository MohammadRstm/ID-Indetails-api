using System.Text.Json.Nodes;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Proton;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Proton.Tools;
using ID_Indetails.api.Proton.Ui;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// Proton opens the Social media area's own records for its staff (16 December 2026): a campaign and a post, found by
/// name and opened by id, each read through its own page's endpoint first. Its staff see no projects, and the pages
/// every area has open in their own area. Every test class shares one database, so each test follows its own rows.
/// </summary>
public class ProtonOpensSocialTests : IClassFixture<ProtonSocialApiFactory>
{
    private readonly ProtonSocialApiFactory _api;
    private readonly AuthTestSteps _steps;
    private readonly SocialTestSteps _social;

    public ProtonOpensSocialTests(ProtonSocialApiFactory api)
    {
        _api = api;
        _steps = new AuthTestSteps(api);
        _social = new SocialTestSteps(api, _steps);
        ((MemoryCache)api.Services.GetRequiredService<IMemoryCache>()).Clear();
        api.Meta.Reset();
    }

    private HttpClient Client => _steps.Client;

    private static string Unique(string text) => $"{text} {Guid.NewGuid().ToString("N")[..6]}";

    private async Task<T> OkAsync<T>(Task<HttpResponseMessage> call)
    {
        var response = await call;
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<T>();
    }

    /// <summary>One tool call on its own typed question: what the app is told to open, if anything, and the tool's result.</summary>
    private async Task<(ProtonUiCommand? Opened, JsonNode Result)> CallAsync(AuthResponse who, string tool, object input)
    {
        _api.Anthropic.Reset();
        _api.Anthropic.Reply(FakeAnthropic.ToolUse(tool, input), FakeAnthropic.Text("Done."));
        var response = await Client.PostJsonAsync("/api/proton/messages", new { text = "Open it" }, who.AccessToken);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        var reply = await response.ReadAsync<ProtonReplyResponse>();
        return (reply.UiCommands.SingleOrDefault(), JsonNode.Parse(_api.Anthropic.ToolResults(1).Single()["content"]!.GetValue<string>())!);
    }

    private static string Status(JsonNode result) => result["status"]!.GetValue<string>();

    private async Task<(SocialCampaignResponse Campaign, SocialPostResponse Post)> CampaignAndPostAsync(AuthResponse superAdmin, AuthResponse staff, string name)
    {
        var connection = await OkAsync<SocialConnectionResponse>(Client.PostEmptyAsync("/api/social/connection/check", superAdmin.AccessToken));
        var account = connection.Accounts.Single(a => a is { Platform: SocialPlatform.Facebook, Status: SocialAccountStatus.Ok }).Id;
        var campaign = await OkAsync<SocialCampaignResponse>(Client.PostJsonAsync("/api/social/campaigns", new { name }, staff.AccessToken));
        var post = await OkAsync<SocialPostResponse>(Client.PostJsonAsync("/api/social/posts", new
        {
            caption = $"The courtyard of {name}, full of light at dusk.",
            media = Array.Empty<object>(),
            targets = new object[] { new { accountId = account, placement = "feed" } },
            campaignId = campaign.Id,
        }, staff.AccessToken));
        return (campaign, post);
    }

    /// <summary>The live failure of 16 December 2026: "open the campaign X" and "open the post Y" were refused.</summary>
    [Fact]
    public async Task A_social_media_admin_finds_and_opens_a_campaign_and_a_post_by_name()
    {
        var (superAdmin, staff) = await _social.PeopleAsync();
        var name = Unique("Summer launch");
        var (campaign, post) = await CampaignAndPostAsync(superAdmin, staff, name);

        var (_, found) = await CallAsync(staff, "find", new { text = name, types = new[] { "social_campaign" } });
        Status(found).ShouldBe("ok", found.ToJsonString());
        var match = found["data"]!["matches"]!.AsArray().Single()!;
        (match["type"]!.GetValue<string>(), match["id"]!.GetValue<long>()).ShouldBe(("social_campaign", campaign.Id));

        var (opened, result) = await CallAsync(staff, "open_record", new { type = "social_campaign", id = campaign.Id });
        Status(result).ShouldBe("ok", result.ToJsonString());
        opened.ShouldBe(new ProtonUiCommand(
            ProtonUiCommandType.OpenRecord, name, campaign.Id, DomainCodes.Social, Kind: ProtonRefType.SocialCampaign));

        var (_, posts) = await CallAsync(staff, "find", new { text = "courtyard", types = new[] { "social_post" } });
        posts["data"]!["matches"]!.AsArray().Select(m => m!["id"]!.GetValue<long>()).ShouldContain(post.Id);
        var (shown, _) = await CallAsync(staff, "open_record", new { type = "social_post", id = post.Id });
        (shown!.Type, shown.Kind, shown.Id, shown.Domain).ShouldBe((ProtonUiCommandType.OpenRecord, ProtonRefType.SocialPost, post.Id, DomainCodes.Social));
        shown.Label.ShouldStartWith($"The courtyard of {name}");

        // a post's own windows: the campaign's form, and the boost window, which spends nothing by opening
        (await CallAsync(staff, "open_surface", new { surface = "edit_social_campaign", id = campaign.Id })).Opened!.Surface.ShouldBe(ProtonSurface.EditSocialCampaign);
    }

    [Fact]
    public async Task A_record_of_an_area_the_user_does_not_have_or_that_does_not_exist_opens_nothing()
    {
        var (superAdmin, staff) = await _social.PeopleAsync();
        var (campaign, _) = await CampaignAndPostAsync(superAdmin, staff, Unique("Autumn"));
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);

        var (none, refused) = await CallAsync(designAdmin, "open_record", new { type = "social_campaign", id = campaign.Id });
        none.ShouldBeNull();
        Status(refused).ShouldNotBe("ok");

        var (missing, notFound) = await CallAsync(staff, "open_record", new { type = "social_campaign", id = long.MaxValue });
        missing.ShouldBeNull();
        Status(notFound).ShouldNotBe("ok");

        // the area's staff see no projects: a project id opens nothing for them
        var (project, _) = await CallAsync(staff, "open_record", new { type = "project", id = 1 });
        project.ShouldBeNull();
    }

    [Fact]
    public async Task The_pages_and_windows_every_area_has_open_in_the_social_media_area_for_its_staff()
    {
        var (_, staff) = await _social.PeopleAsync();

        (await CallAsync(staff, "open_page", new { page = "messages" })).Opened.ShouldBe(new ProtonUiCommand(
            ProtonUiCommandType.OpenPage, "messages", Domain: DomainCodes.Social, Page: ProtonPage.Messages));
        (await CallAsync(staff, "open_page", new { page = "notifications" })).Opened!.Domain.ShouldBe(DomainCodes.Social);
        (await CallAsync(staff, "open_page", new { page = "social_settings" })).Opened!.Page.ShouldBe(ProtonPage.SocialSettings);
        (await CallAsync(staff, "open_surface", new { surface = "settings_section", section = "media" })).Opened!.Domain.ShouldBe(DomainCodes.Social);
        (await CallAsync(staff, "open_surface", new { surface = "my_access" })).Opened!.Domain.ShouldBe(DomainCodes.Social);

        // a business's settings section isn't in a service area's settings
        var (finance, refused) = await CallAsync(staff, "open_surface", new { surface = "settings_section", section = "finance" });
        finance.ShouldBeNull();
        Status(refused).ShouldNotBe("ok");
    }
}
