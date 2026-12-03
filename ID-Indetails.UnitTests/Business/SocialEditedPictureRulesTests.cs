using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Enums;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

/// <summary>A picture edited by hand has to be of its placement's shape already: the API never crops an edit again.</summary>
public class SocialEditedPictureRulesTests
{
    [Theory]
    [InlineData(1080, 1350)] // 4:5, the tallest
    [InlineData(1080, 1080)]
    [InlineData(1910, 1000)] // 1.91:1, the widest
    [InlineData(1079, 1350)] // a pixel off from rounding a crop
    [InlineData(4096, 3072)] // larger than is sent: it is made smaller, not refused
    public void A_feed_picture_between_the_tallest_and_widest_shapes_is_taken(int width, int height)
        => SocialPostRules.CheckEdited(width, height, SocialShape.Feed).ShouldBeNull();

    [Theory]
    [InlineData(1000, 1300)] // taller than 4:5
    [InlineData(2000, 1000)] // wider than 1.91:1
    [InlineData(1080, 1920)] // a story's shape
    public void A_feed_picture_of_another_shape_is_refused(int width, int height)
        => SocialPostRules.CheckEdited(width, height, SocialShape.Feed)!.ShouldContain("between 4:5");

    [Fact]
    public void A_story_picture_is_nine_by_sixteen()
    {
        SocialPostRules.CheckEdited(1080, 1920, SocialShape.Vertical).ShouldBeNull();
        SocialPostRules.CheckEdited(720, 1280, SocialShape.Vertical).ShouldBeNull();
        SocialPostRules.CheckEdited(1081, 1920, SocialShape.Vertical).ShouldBeNull();
        SocialPostRules.CheckEdited(1080, 1350, SocialShape.Vertical)!.ShouldContain("9:16");
        SocialPostRules.CheckEdited(1920, 1080, SocialShape.Vertical)!.ShouldContain("9:16");
    }

    [Fact]
    public void A_picture_narrower_than_instagram_takes_is_refused_whatever_its_shape()
    {
        SocialPostRules.CheckEdited(319, 319, SocialShape.Feed)!.ShouldContain("at least 320 pixels wide");
        SocialPostRules.CheckEdited(315, 560, SocialShape.Vertical)!.ShouldContain("at least 320 pixels wide");
        SocialPostRules.CheckEdited(320, 320, SocialShape.Feed).ShouldBeNull();
    }
}
