using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Enums;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class SocialEnquiryRulesTests
{
    [Theory]
    [InlineData("instagram", "instagram")]
    [InlineData(" Paid_Social ", "paid_social")]
    [InlineData("hl-c12", "hl-c12")]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    [InlineData("<script>", null)]
    [InlineData("a b", null)]
    [InlineData("-leading", null)]
    [InlineData("name@example.com", null)]
    public void A_tag_is_kept_only_when_it_is_a_plain_one(string? given, string? kept)
        => SocialEnquiryRules.Tag(given, SocialEnquiryRules.MaxSourceLength).ShouldBe(kept);

    [Fact]
    public void A_tag_longer_than_its_column_is_dropped_not_cut()
    {
        SocialEnquiryRules.Tag(new string('a', 40), 40).ShouldNotBeNull();
        SocialEnquiryRules.Tag(new string('a', 41), 40).ShouldBeNull();
    }

    [Theory]
    [InlineData("instagram", ClientSource.Instagram)]
    [InlineData("facebook", ClientSource.Facebook)]
    [InlineData("newsletter", ClientSource.Website)]
    [InlineData(null, ClientSource.Website)]
    public void A_client_found_the_company_where_the_enquiry_s_link_says(string? source, ClientSource found)
        => SocialEnquiryRules.SourceOf(source).ShouldBe(found);

    [Fact]
    public void An_enquiry_is_kept_twelve_months()
        => SocialEnquiryRules.DeleteBefore(new DateTime(2026, 12, 11, 8, 0, 0, DateTimeKind.Utc)).ShouldBe(new DateTime(2025, 12, 11, 8, 0, 0, DateTimeKind.Utc));

    [Fact]
    public void A_long_message_shows_its_start()
    {
        SocialEnquiryRules.Start("Short").ShouldBe("Short");
        var start = SocialEnquiryRules.Start(new string('a', 159) + " " + new string('b', 50));
        start.ShouldBe(new string('a', 159) + "…");
    }
}
