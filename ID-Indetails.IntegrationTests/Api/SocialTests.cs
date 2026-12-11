using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>Same API with Meta switched on, answered by <see cref="ApiFactory.Meta"/>.</summary>
public sealed class SocialApiFactory : ApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Social:Meta:Enabled", "true");
        builder.UseSetting("Social:Meta:AppId", "1000");
        builder.UseSetting("Social:Meta:AppSecret", "not a real secret");
        builder.UseSetting("Social:Meta:AccessToken", "not a real token");
        builder.UseSetting("Social:Meta:PageId", "111");
    }
}

/// <summary>Social media as a domain of its own, its settings and its connection to Meta (docs/social-media.md).</summary>
public class SocialTests : IClassFixture<SocialApiFactory>
{
    private const string Settings = "/api/social/settings";
    private const string Connection = "/api/social/connection";

    private readonly SocialApiFactory _api;
    private readonly AuthTestSteps _steps;

    public SocialTests(SocialApiFactory api)
    {
        _api = api;
        _steps = new AuthTestSteps(api);
        // every test starts with no check remembered and Meta answering
        ((MemoryCache)api.Services.GetRequiredService<IMemoryCache>()).Clear();
        api.Meta.Reset();
    }

    private HttpClient Client => _steps.Client;

    /// <summary>An id no other test uses, so each test follows its own accounts.</summary>
    private static string NewId() => Random.Shared.NextInt64(1_000_000_000, 9_999_999_999).ToString();

    private (string Page, string Instagram) UsePage(bool instagram = true)
    {
        var (page, linked) = (NewId(), NewId());
        _api.Meta.Page = new MetaPage(page, "ID InDetails", true, instagram ? new MetaInstagramAccount(linked, "idindetails") : null);
        return (page, linked);
    }

    private async Task<CurrentUserResponse> MeAsync(AuthResponse who)
        => await (await Client.GetAsync("/api/auth/me", who.AccessToken)).ReadAsync<CurrentUserResponse>();

    private async Task<SocialConnectionResponse> CheckAsync(AuthResponse who)
    {
        var response = await Client.PostEmptyAsync($"{Connection}/check", who.AccessToken);
        ((int)response.StatusCode).ShouldBe(200, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<SocialConnectionResponse>();
    }

    private static SocialAccountResponse Account(SocialConnectionResponse connection, string externalId)
        => connection.Accounts.Single(a => a.ExternalId == externalId);

    /// <summary>The same account as stored: the database keeps its times to the millisecond.</summary>
    private static void ShouldBeStored(SocialAccountResponse read, SocialAccountResponse answered)
    {
        read.LastCheckedAt.ShouldBe(answered.LastCheckedAt, TimeSpan.FromMilliseconds(1));
        read.ShouldBe(answered with { LastCheckedAt = read.LastCheckedAt });
    }

    private async Task GrantAsync(AuthResponse superAdmin, AuthResponse who, string code)
    {
        var grant = await Client.PutJsonAsync(
            $"/api/users/{who.User.Id}/permissions",
            new { changes = new[] { new { code, action = "grant", reason = "Integration test" } } },
            superAdmin.AccessToken);
        grant.IsSuccessStatusCode.ShouldBeTrue(await grant.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Social_media_staff_are_admins_who_draft_and_reach_only_social_media()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();

        await (await Client.PostJsonAsync("/api/invitations",
                new { email = $"social-{Guid.NewGuid():N}@example.com", role = RoleCodes.Employee, domainCode = DomainCodes.Social }, superAdmin.AccessToken))
            .ShouldFailWithAsync(403, ErrorCodes.InvitationNotAllowed);
        var (_, _, staff) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Social);

        var me = await MeAsync(staff);
        me.Domain.ShouldBe(DomainCodes.Social);
        me.VisibleDomains.ShouldBe([DomainCodes.Social]);
        // their own area's three, and Proton, which drafts and schedules their posts
        me.Permissions.ShouldBe(
            [PermissionCodes.SocialView, PermissionCodes.SocialManage, PermissionCodes.SocialAnalyticsView, PermissionCodes.SocialEnquiriesView, PermissionCodes.ProtonUse], ignoreOrder: true);

        (await Client.GetAsync(Settings, staff.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
        (await Client.GetAsync(Connection, staff.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
        // the settings and the connection check are for those who publish
        await (await Client.PutJsonAsync(Settings, new { keepOriginals = false, retentionDays = 60 }, staff.AccessToken))
            .ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.PostEmptyAsync($"{Connection}/check", staff.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        _api.Meta.Calls.ShouldBe(0);

        await (await Client.GetAsync("/api/projects", staff.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.GetAsync("/api/website/projects", staff.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        // the businesses' pages have no social media version
        await (await Client.GetAsync($"/api/dashboard/{DomainCodes.Social}", superAdmin.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);
        await (await Client.GetAsync($"/api/domain-settings/{DomainCodes.Social}", superAdmin.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);
    }

    [Fact]
    public async Task Other_staff_reach_social_media_only_once_given_one_of_its_permissions()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var (_, _, websiteStaff) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Website);

        await (await Client.GetAsync(Settings)).ShouldFailWithAsync(401, ErrorCodes.Unauthenticated);
        foreach (var other in new[] { designAdmin, websiteStaff })
        {
            await (await Client.GetAsync(Settings, other.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
            await (await Client.GetAsync(Connection, other.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
            await (await Client.PutJsonAsync(Settings, new { keepOriginals = false, retentionDays = 60 }, other.AccessToken))
                .ShouldFailWithAsync(403, ErrorCodes.Forbidden);
            await (await Client.PostEmptyAsync($"{Connection}/check", other.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        }

        // seeing social media isn't publishing on it
        await GrantAsync(superAdmin, designAdmin, PermissionCodes.SocialView);
        (await MeAsync(designAdmin)).VisibleDomains.ShouldBe([DomainCodes.Design, DomainCodes.Social]);
        (await Client.GetAsync(Settings, designAdmin.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
        await (await Client.PostEmptyAsync($"{Connection}/check", designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);

        await GrantAsync(superAdmin, designAdmin, PermissionCodes.SocialPublish);
        UsePage();
        (await CheckAsync(designAdmin)).Problems.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_settings_start_from_their_defaults_and_are_changed_by_those_who_publish()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();

        // the one settings row is every test class's, so only what never changes is read before saving
        var before = await (await Client.GetAsync(Settings, superAdmin.AccessToken)).ReadAsync<SocialSettingsResponse>();
        (before.MinRetentionDays, before.MaxRetentionDays, before.MaxSignOffLength).ShouldBe((30, 730, 500));

        var saved = await (await Client.PutJsonAsync(Settings, new { keepOriginals = false, retentionDays = 180 }, superAdmin.AccessToken))
            .ReadAsync<SocialSettingsResponse>();
        saved.KeepOriginals.ShouldBeFalse();
        saved.RetentionDays.ShouldBe(180);
        saved.UpdatedAt.ShouldNotBeNull();
        var read = await (await Client.GetAsync(Settings, superAdmin.AccessToken)).ReadAsync<SocialSettingsResponse>();
        read.UpdatedAt!.Value.ShouldBe(saved.UpdatedAt!.Value, TimeSpan.FromMilliseconds(1));
        read.ShouldBe(saved with { UpdatedAt = read.UpdatedAt });

        foreach (var days in new[] { 29, 731 })
        {
            var refused = await (await Client.PutJsonAsync(Settings, new { keepOriginals = true, retentionDays = days }, superAdmin.AccessToken))
                .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
            refused.Errors!.Keys.ShouldBe(["retentionDays"]);
        }
    }

    [Fact]
    public async Task A_check_keeps_the_page_and_its_instagram_account_and_says_where_things_stand()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, staff) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Social);
        var (page, instagram) = UsePage();
        _api.Meta.Quota = new MetaQuota(3, 50);

        var connection = await CheckAsync(superAdmin);

        connection.Configured.ShouldBeTrue();
        connection.Problems.ShouldBeEmpty();
        connection.TokenExpiresAt.ShouldBeNull();
        connection.InstagramQuota.ShouldBe(new SocialQuotaResponse(3, 50));
        connection.CheckedAt.ShouldNotBeNull();
        var facebook = Account(connection, page);
        facebook.Platform.ShouldBe(SocialPlatform.Facebook);
        facebook.Name.ShouldBe("ID InDetails");
        facebook.Status.ShouldBe(SocialAccountStatus.Ok);
        facebook.StatusNote.ShouldBeNull();
        var linked = Account(connection, instagram);
        linked.Platform.ShouldBe(SocialPlatform.Instagram);
        linked.Name.ShouldBe("@idindetails");
        linked.Username.ShouldBe("idindetails");
        linked.Status.ShouldBe(SocialAccountStatus.Ok);

        // everyone in the area reads the same, and Meta isn't asked again
        var asked = _api.Meta.Calls;
        var read = await (await Client.GetAsync(Connection, staff.AccessToken)).ReadAsync<SocialConnectionResponse>();
        ShouldBeStored(Account(read, page), facebook);
        ShouldBeStored(Account(read, instagram), linked);
        read.InstagramQuota.ShouldBe(connection.InstagramQuota);
        read.CheckedAt.ShouldBe(connection.CheckedAt);
        _api.Meta.Calls.ShouldBe(asked);
    }

    [Fact]
    public async Task What_meta_refuses_is_explained_and_marks_the_accounts_already_known()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (page, instagram) = UsePage();
        await CheckAsync(superAdmin);

        _api.Meta.Token = new MetaToken(false, [], null);
        var refused = await CheckAsync(superAdmin);
        refused.Problems.ShouldBe([SocialRules.TokenRefusedMessage]);
        refused.InstagramQuota.ShouldBeNull();
        Account(refused, page).Status.ShouldBe(SocialAccountStatus.NeedsAttention);
        Account(refused, page).StatusNote.ShouldBe(SocialRules.TokenRefusedMessage);
        Account(refused, instagram).Status.ShouldBe(SocialAccountStatus.NeedsAttention);

        _api.Meta.Token = new MetaToken(true, FakeMeta.EveryPermission, null);
        _api.Meta.RefusesApp = true;
        (await CheckAsync(superAdmin)).Problems.ShouldBe([SocialRules.AppRefusedMessage]);

        _api.Meta.RefusesApp = false;
        _api.Meta.RefusesPage = true;
        (await CheckAsync(superAdmin)).Problems.ShouldBe([SocialRules.PageRefusedMessage]);

        _api.Meta.RefusesPage = false;
        var back = await CheckAsync(superAdmin);
        back.Problems.ShouldBeEmpty();
        Account(back, page).Status.ShouldBe(SocialAccountStatus.Ok);
        Account(back, page).StatusNote.ShouldBeNull();
        Account(back, instagram).Status.ShouldBe(SocialAccountStatus.Ok);
    }

    [Fact]
    public async Task A_token_missing_instagram_s_permissions_still_publishes_to_the_page()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (page, instagram) = UsePage();
        _api.Meta.Token = new MetaToken(true, ["pages_manage_posts", "pages_read_engagement"], null);

        var connection = await CheckAsync(superAdmin);

        Account(connection, page).Status.ShouldBe(SocialAccountStatus.Ok);
        Account(connection, instagram).Status.ShouldBe(SocialAccountStatus.NeedsAttention);
        Account(connection, instagram).StatusNote!.ShouldContain("instagram_content_publish");
        connection.InstagramQuota.ShouldBeNull();
    }

    [Fact]
    public async Task A_token_about_to_end_is_reported_while_everything_still_works()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (page, _) = UsePage();
        var ends = DateTime.UtcNow.AddDays(7);
        _api.Meta.Token = new MetaToken(true, FakeMeta.EveryPermission, ends);

        var connection = await CheckAsync(superAdmin);

        connection.Problems.ShouldHaveSingleItem().ShouldContain("ends on");
        connection.TokenExpiresAt!.Value.ShouldBe(ends, TimeSpan.FromSeconds(1));
        Account(connection, page).Status.ShouldBe(SocialAccountStatus.Ok);
    }

    [Fact]
    public async Task An_account_that_is_replaced_or_unlinked_stays_as_disconnected()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (oldPage, oldInstagram) = UsePage();
        await CheckAsync(superAdmin);

        var (newPage, newInstagram) = UsePage();
        var moved = await CheckAsync(superAdmin);
        Account(moved, oldPage).Status.ShouldBe(SocialAccountStatus.Disconnected);
        Account(moved, oldPage).StatusNote.ShouldBe(SocialRules.DisconnectedNote);
        Account(moved, oldInstagram).Status.ShouldBe(SocialAccountStatus.Disconnected);
        Account(moved, newPage).Status.ShouldBe(SocialAccountStatus.Ok);
        Account(moved, newInstagram).Status.ShouldBe(SocialAccountStatus.Ok);

        _api.Meta.Page = new MetaPage(newPage, "ID InDetails", true, null);
        var unlinked = await CheckAsync(superAdmin);
        unlinked.Problems.ShouldBe([SocialRules.NoInstagramMessage]);
        Account(unlinked, newPage).Status.ShouldBe(SocialAccountStatus.Ok);
        Account(unlinked, newInstagram).Status.ShouldBe(SocialAccountStatus.Disconnected);
        Account(unlinked, newInstagram).StatusNote!.ShouldContain("no longer linked");
    }

    [Fact]
    public async Task A_meta_that_is_down_fails_the_check_and_changes_nothing()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (page, _) = UsePage();
        var before = Account(await CheckAsync(superAdmin), page);

        _api.Meta.Down = true;
        await (await Client.PostEmptyAsync($"{Connection}/check", superAdmin.AccessToken)).ShouldFailWithAsync(503, ErrorCodes.SocialUnavailable);

        var read = await (await Client.GetAsync(Connection, superAdmin.AccessToken)).ReadAsync<SocialConnectionResponse>();
        ShouldBeStored(Account(read, page), before);
    }
}

/// <summary>Social media before Meta is set up on the server: the area opens, and says it isn't connected.</summary>
public class SocialNotConfiguredTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);

    [Fact]
    public async Task Without_meta_s_settings_the_area_opens_and_says_it_is_not_connected()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var client = _steps.Client;

        var connection = await (await client.GetAsync("/api/social/connection", superAdmin.AccessToken)).ReadAsync<SocialConnectionResponse>();
        connection.Configured.ShouldBeFalse();
        connection.Accounts.ShouldBeEmpty();
        connection.Problems.ShouldBeEmpty();
        connection.CheckedAt.ShouldBeNull();

        await (await client.PostEmptyAsync("/api/social/connection/check", superAdmin.AccessToken))
            .ShouldFailWithAsync(503, ErrorCodes.SocialNotConfigured);
        api.Meta.Calls.ShouldBe(0);
        (await client.GetAsync("/api/social/settings", superAdmin.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
    }
}
