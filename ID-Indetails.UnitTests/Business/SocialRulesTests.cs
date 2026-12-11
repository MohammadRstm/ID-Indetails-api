using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Enums;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class SocialRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 3, 9, 0, 0, DateTimeKind.Utc);

    private static readonly string[] Everything = ["pages_show_list", "pages_manage_posts", "pages_read_engagement", "instagram_basic", "instagram_content_publish",
        "read_insights", "instagram_manage_insights"];

    private static MetaToken Token(params string[] scopes) => new(true, scopes, null);

    private static MetaPage Page(bool canPublish = true, bool instagram = true)
        => new("111", "ID InDetails", canPublish, instagram ? new MetaInstagramAccount("222", "idindetails") : null);

    [Fact]
    public void A_working_token_and_a_linked_instagram_account_are_both_ready()
    {
        var findings = SocialRules.Check(Token(Everything), Page(), Now);

        findings.Problems.ShouldBeEmpty();
        findings.Accounts.ShouldBe(
        [
            new AccountFinding(SocialPlatform.Facebook, "111", "ID InDetails", null, SocialAccountStatus.Ok, null),
            new AccountFinding(SocialPlatform.Instagram, "222", "@idindetails", "idindetails", SocialAccountStatus.Ok, null),
        ]);
    }

    [Fact]
    public void A_token_meta_no_longer_accepts_stops_everything()
    {
        var findings = SocialRules.Check(new MetaToken(false, Everything, null), Page(), Now);

        findings.Problems.ShouldBe([SocialRules.TokenRefusedMessage]);
        findings.Accounts.ShouldBeEmpty();
    }

    [Fact]
    public void A_page_meta_cannot_open_is_said_so()
    {
        var findings = SocialRules.Check(Token(Everything), null, Now);

        findings.Problems.ShouldBe([SocialRules.PageRefusedMessage]);
        findings.Accounts.ShouldBeEmpty();
    }

    [Fact]
    public void A_missing_page_permission_stops_the_page_and_instagram_with_it()
    {
        var findings = SocialRules.Check(Token("pages_read_engagement", "instagram_basic", "instagram_content_publish"), Page(), Now);

        findings.Accounts.ShouldAllBe(a => a.Status == SocialAccountStatus.NeedsAttention);
        findings.Accounts[0].Note.ShouldBe("The access token is missing the permission pages_manage_posts. Generate a new token with it.");
        findings.Accounts[1].Note.ShouldBe(findings.Accounts[0].Note);
    }

    [Fact]
    public void Missing_instagram_permissions_stop_instagram_only()
    {
        var findings = SocialRules.Check(Token("pages_manage_posts", "pages_read_engagement"), Page(), Now);

        findings.Accounts[0].Status.ShouldBe(SocialAccountStatus.Ok);
        findings.Accounts[1].Status.ShouldBe(SocialAccountStatus.NeedsAttention);
        findings.Accounts[1].Note.ShouldBe(
            "The access token is missing the permissions instagram_basic, instagram_content_publish. Generate a new token with them.");
    }

    [Fact]
    public void A_token_that_cannot_read_figures_still_publishes_and_says_so()
    {
        var findings = SocialRules.Check(Token("pages_manage_posts", "pages_read_engagement", "instagram_basic", "instagram_content_publish"), Page(), Now);

        findings.Accounts.ShouldAllBe(a => a.Status == SocialAccountStatus.Ok);
        findings.Problems.ShouldBe(
            ["Posts can go out, but the figures can't be read: the access token is missing the permissions read_insights and instagram_manage_insights."]);
        // with no Instagram account linked, only the Page's permission is missed
        SocialRules.Check(Token("pages_manage_posts", "pages_read_engagement"), Page(instagram: false), Now).Problems
            .ShouldContain("Posts can go out, but the figures can't be read: the access token is missing the permission read_insights.");
    }

    [Theory]
    [InlineData(200, SocialRules.AppBlockedMessage)]
    [InlineData(190, SocialRules.AppRefusedMessage)]
    [InlineData(null, SocialRules.AppRefusedMessage)]
    public void A_blocked_app_is_told_apart_from_a_wrong_app_id_or_secret(int? metaCode, string said)
        => SocialRules.AppRefused(metaCode).ShouldBe(said);

    [Fact]
    public void A_token_that_cannot_get_the_page_s_own_token_cannot_publish()
    {
        var findings = SocialRules.Check(Token(Everything), Page(canPublish: false), Now);

        findings.Accounts.ShouldAllBe(a => a.Status == SocialAccountStatus.NeedsAttention);
        findings.Accounts[0].Note!.ShouldContain("can't publish to this Page");
    }

    [Fact]
    public void A_page_with_no_instagram_account_linked_publishes_to_facebook_only()
    {
        var findings = SocialRules.Check(Token(Everything), Page(instagram: false), Now);

        findings.Problems.ShouldBe([SocialRules.NoInstagramMessage]);
        findings.Accounts.Select(a => a.Platform).ShouldBe([SocialPlatform.Facebook]);
    }

    [Theory]
    [InlineData(14, true)]
    [InlineData(15, false)]
    public void A_token_ending_within_two_weeks_is_reported(int days, bool reported)
    {
        var findings = SocialRules.Check(new MetaToken(true, Everything, Now.AddDays(days)), Page(), Now);

        findings.Problems.Count.ShouldBe(reported ? 1 : 0);
        findings.Accounts.ShouldAllBe(a => a.Status == SocialAccountStatus.Ok);
    }

    [Fact]
    public void An_instagram_account_without_a_handle_is_named_after_the_page()
    {
        var page = new MetaPage("111", "ID InDetails", true, new MetaInstagramAccount("222", null));

        SocialRules.Check(Token(Everything), page, Now).Accounts[1].Name.ShouldBe("ID InDetails");
    }

    [Fact]
    public void Meta_s_settings_are_only_checked_while_switched_on()
    {
        new MetaOptions().Problem().ShouldBeNull();
        new MetaOptions { Enabled = true }.Problem()!.ShouldContain("AppId");
        new MetaOptions { Enabled = true, AppId = "123" }.Problem()!.ShouldContain("AppSecret");
        new MetaOptions { Enabled = true, AppId = "123", AppSecret = "s" }.Problem()!.ShouldContain("AccessToken");
        new MetaOptions { Enabled = true, AppId = "123", AppSecret = "s", AccessToken = "t", PageId = "my-page" }.Problem()!.ShouldContain("PageId");
        new MetaOptions { Enabled = true, AppId = "123", AppSecret = "s", AccessToken = "t", PageId = "456" }.Problem().ShouldBeNull();
    }

    [Fact]
    public void Until_the_settings_are_saved_originals_are_kept_and_media_stays_ninety_days()
    {
        var settings = new ID_Indetails.api.Models.SocialSettings();

        (settings.KeepOriginals, settings.RetentionDays, settings.LogoAssetId, settings.CaptionSignOff).ShouldBe((true, 90, null, null));
    }
}
