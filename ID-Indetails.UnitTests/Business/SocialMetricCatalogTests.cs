using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Enums;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class SocialMetricCatalogTests
{
    [Fact]
    public void Each_figure_is_asked_once_for_its_level_and_every_level_has_some()
    {
        SocialMetricCatalog.All.Select(p => (p.Level, p.Metric)).ShouldBeUnique();
        SocialMetricCatalog.All.Select(p => p.Level).Distinct().Count().ShouldBe(Enum.GetValues<SocialMetricLevel>().Length);
        // a name goes into an address as it is, so it holds nothing an address would read as its own
        SocialMetricCatalog.All.ShouldAllBe(p => p.Metric.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'));
    }

    [Fact]
    public void The_figures_meta_retired_are_not_asked_for()
    {
        string[] retired = ["impressions", "plays", "video_views", "post_impressions", "page_impressions_unique", "page_fans", "page_fan_adds"];

        SocialMetricCatalog.All.Select(p => p.Metric).ShouldNotContain(m => retired.Contains(m));
        // a Facebook reel is asked on its own edge
        SocialMetricCatalog.All.Where(p => p.Level == SocialMetricLevel.FacebookReel).ShouldAllBe(p => p.Edge == "video_insights");
        SocialMetricCatalog.All.Where(p => p.Level != SocialMetricLevel.FacebookReel).ShouldAllBe(p => p.Edge == "insights");
    }

    [Theory]
    [InlineData(SocialPlatform.Instagram, SocialPlacement.Feed, SocialMetricLevel.InstagramPost)]
    [InlineData(SocialPlatform.Instagram, SocialPlacement.Reel, SocialMetricLevel.InstagramReel)]
    [InlineData(SocialPlatform.Instagram, SocialPlacement.Story, SocialMetricLevel.InstagramStory)]
    [InlineData(SocialPlatform.Facebook, SocialPlacement.Feed, SocialMetricLevel.FacebookPost)]
    [InlineData(SocialPlatform.Facebook, SocialPlacement.Reel, SocialMetricLevel.FacebookReel)]
    [InlineData(SocialPlatform.Facebook, SocialPlacement.Story, SocialMetricLevel.FacebookStory)]
    public void A_post_s_place_has_its_level_on_its_own_platform(SocialPlatform platform, SocialPlacement placement, SocialMetricLevel level)
    {
        SocialMetricCatalog.LevelOf(platform, placement).ShouldBe(level);
        SocialMetricCatalog.PlatformOf(level).ShouldBe(platform);
    }

    [Fact]
    public void A_long_reason_is_cut_to_what_is_kept()
    {
        SocialMetricCatalog.Note(null).ShouldBeNull();
        SocialMetricCatalog.Note("Short.").ShouldBe("Short.");
        SocialMetricCatalog.Note(new string('x', 400))!.Length.ShouldBe(SocialMetricCatalog.NoteLength);
    }
}
