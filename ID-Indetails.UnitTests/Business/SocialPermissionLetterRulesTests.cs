using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Enums;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class SocialPermissionLetterRulesTests
{
    private static readonly SocialPlatform[] Both = [SocialPlatform.Facebook, SocialPlatform.Instagram];

    [Fact]
    public void The_letter_says_what_would_be_shared_where_and_that_the_client_may_say_no()
    {
        var body = SocialPermissionLetterRules.Body(
            "ID InDetails", "  Villa Rizk  ", "photographs of the finished house and a short description of its design.", Both, null, null);

        body.ShouldBe(
        [
            "ID InDetails would like to show Villa Rizk on our Facebook page and our Instagram account, and we are writing to ask whether you agree.",
            "What we would share: photographs of the finished house and a short description of its design.",
            "We would not name you, and we would not say where the project is beyond its town or city, unless you tell us you would like us to.",
            "You are free to say no, and you can change your mind later: tell us at any time and we will take the posts down from our pages.",
        ]);
    }

    [Fact]
    public void A_credit_and_a_day_to_answer_by_are_said_when_given()
    {
        var body = SocialPermissionLetterRules.Body(
            "ID InDetails", "Villa Rizk", "photographs", [SocialPlatform.Instagram], "the Rizk family", new DateOnly(2027, 1, 15));

        body[0].ShouldContain("on our Instagram account,");
        body[2].ShouldBe("How we would name you: the Rizk family.");
        body[3].ShouldBe("If you can, please let us know by January 15, 2027.");
        body.Count.ShouldBe(5);
    }

    [Theory]
    [InlineData(SocialPlatform.Facebook, "our Facebook page")]
    [InlineData(SocialPlatform.Instagram, "our Instagram account")]
    public void One_platform_is_named_alone(SocialPlatform platform, string words)
        => SocialPermissionLetterRules.Places([platform]).ShouldBe(words);

    [Theory]
    [InlineData("Villa Rizk", "villa-rizk")]
    [InlineData("  Beit Méry — House 12!  ", "beit-m-ry-house-12")]
    [InlineData("../../etc/passwd", "etc-passwd")]
    [InlineData("فيلا", "project")]
    public void A_file_is_named_after_the_project_in_safe_characters_only(string title, string slug)
        => SocialPermissionLetterRules.Slug(title).ShouldBe(slug);

    [Fact]
    public void A_long_title_makes_a_short_file_name()
        => SocialPermissionLetterRules.Slug(new string('a', 200)).Length.ShouldBe(60);
}
