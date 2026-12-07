using ID_Indetails.api.Business.Social;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class SocialAnalyticsRulesTests
{
    [Fact]
    public void Interactions_are_likes_comments_shares_and_saves_and_an_unknown_figure_counts_as_nothing()
    {
        SocialAnalyticsRules.Interactions(14, 3, 2, 5).ShouldBe(24);
        SocialAnalyticsRules.Interactions(14, null, null, 5).ShouldBe(19);
        SocialAnalyticsRules.Interactions(null, null, null, null).ShouldBe(0);
    }

    [Fact]
    public void A_running_figure_s_change_is_its_last_reading_less_its_first()
    {
        SocialAnalyticsRules.Change([1500, 1510, 1540]).ShouldBe(40);
        SocialAnalyticsRules.Change([1500, 1480]).ShouldBe(-20);
        // days the platform gave nothing are passed over
        SocialAnalyticsRules.Change([null, 1500, null, 1530]).ShouldBe(30);
        // one reading says where it stands, not how it moved
        SocialAnalyticsRules.Change([1500]).ShouldBeNull();
        SocialAnalyticsRules.Change([null, null]).ShouldBeNull();
        SocialAnalyticsRules.Change([]).ShouldBeNull();
    }

    [Fact]
    public void A_span_left_out_is_the_last_thirty_days()
    {
        var today = new DateOnly(2026, 12, 4);

        SocialAnalyticsRules.Range(null, null, today).ShouldBe((new DateOnly(2026, 11, 5), today));
        SocialAnalyticsRules.Range(null, new DateOnly(2026, 10, 31), today).ShouldBe((new DateOnly(2026, 10, 2), new DateOnly(2026, 10, 31)));
        SocialAnalyticsRules.Range(new DateOnly(2026, 1, 1), null, today).ShouldBe((new DateOnly(2026, 1, 1), today));
        SocialAnalyticsRules.Range(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31), today).ShouldBe((new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31)));
    }
}
