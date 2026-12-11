using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Enums;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class SocialLinkRulesTests
{
    [Fact]
    public void A_link_carries_the_platform_whether_it_is_paid_and_the_campaign()
    {
        SocialLinkRules.Url("https://id-indetails.com/", "/projects/villa-x", SocialPlatform.Instagram, paid: false, campaignId: 12)
            .ShouldBe("https://id-indetails.com/projects/villa-x?utm_source=instagram&utm_medium=social&utm_campaign=hl-c12");
        SocialLinkRules.Url("https://id-indetails.com", null, SocialPlatform.Facebook, paid: true, campaignId: null)
            .ShouldBe("https://id-indetails.com/?utm_source=facebook&utm_medium=paid_social&utm_campaign=hl-bio");
    }

    [Theory]
    [InlineData("hl-c12", 12L)]
    [InlineData(" HL-C7 ", 7L)]
    [InlineData("hl-bio", null)]
    [InlineData("hl-c0", null)]
    [InlineData("hl-c-3", null)]
    [InlineData("hl-c12x", null)]
    [InlineData("spring-sale", null)]
    [InlineData(null, null)]
    public void A_tag_names_its_campaign_only_when_Hourline_wrote_it(string? tag, long? campaign)
        => SocialLinkRules.CampaignOf(tag).ShouldBe(campaign);

    [Theory]
    [InlineData("hl-bio", true)]
    [InlineData("hl-c4", true)]
    [InlineData("hl-something", false)]
    [InlineData("(not set)", false)]
    public void Only_Hourlines_own_tags_are_kept(string tag, bool ours) => SocialLinkRules.IsOurs(tag).ShouldBe(ours);

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("/", true)]
    [InlineData("/projects/villa-x", true)]
    [InlineData("projects", false)]
    [InlineData("//evil.example", false)]
    [InlineData("https://evil.example", false)]
    [InlineData("/a?utm_source=x", false)]
    [InlineData("/a#b", false)]
    [InlineData("/a\\b", false)]
    [InlineData("/a b", false)]
    public void A_page_is_a_plain_path_on_the_company_s_own_website(string? path, bool allowed)
        => SocialLinkRules.IsPath(path).ShouldBe(allowed);

    [Fact]
    public void A_source_reads_back_as_its_platform()
    {
        SocialLinkRules.PlatformOf(" Instagram ").ShouldBe(SocialPlatform.Instagram);
        SocialLinkRules.PlatformOf(SocialLinkRules.Source(SocialPlatform.Facebook)).ShouldBe(SocialPlatform.Facebook);
        SocialLinkRules.PlatformOf("newsletter").ShouldBeNull();
    }
}
