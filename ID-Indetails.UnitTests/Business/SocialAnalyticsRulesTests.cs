using ID_Indetails.api.Enums;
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

    [Theory]
    [InlineData("2026-12-01", "2026-12-01", 0, false)]
    [InlineData("2026-12-01", "2026-12-08", 7, false)]
    [InlineData("2026-12-01", "2026-12-28", 27, false)]
    [InlineData("2026-12-01", "2026-12-29", 28, true)]
    // a reading can't be older than its post: a clock that disagrees counts as the first day
    [InlineData("2026-12-02", "2026-12-01", 0, false)]
    public void A_reading_knows_how_old_its_post_was_and_whether_it_had_settled(string publishedOn, string day, int age, bool settled)
    {
        var days = SocialAnalyticsRules.AgeDays(DateOnly.Parse(publishedOn), DateOnly.Parse(day));

        days.ShouldBe(age);
        SocialAnalyticsRules.IsSettled(days).ShouldBe(settled);
    }

    [Theory]
    [InlineData(SocialPlacement.Story, 1, false, SocialItemFormat.Story)]
    [InlineData(SocialPlacement.Reel, 1, true, SocialItemFormat.Reel)]
    [InlineData(SocialPlacement.Feed, 0, false, SocialItemFormat.Text)]
    [InlineData(SocialPlacement.Feed, 1, true, SocialItemFormat.Video)]
    [InlineData(SocialPlacement.Feed, 3, false, SocialItemFormat.Carousel)]
    [InlineData(SocialPlacement.Feed, 1, false, SocialItemFormat.Picture)]
    public void A_place_s_format_comes_from_where_it_went_and_what_it_carries(SocialPlacement placement, int media, bool video, SocialItemFormat format)
        => SocialAnalyticsRules.FormatOf(placement, media, video).ShouldBe(format);

    [Theory]
    [InlineData(null, true)]
    [InlineData("2026-12-04", true)]
    [InlineData("2026-12-05", false)]
    [InlineData("2026-12-11", false)]
    public void An_audience_is_read_again_a_week_after_its_last_snapshot(string? last, bool due)
        => SocialAnalyticsRules.AudienceDue(last is null ? null : DateOnly.Parse(last), new DateOnly(2026, 12, 11)).ShouldBe(due);

    [Fact]
    public void A_platform_s_parts_are_kept_one_to_a_key_and_fit_the_column()
    {
        var parts = SocialAnalyticsRules.Parts(
        [
            new MetaPart(" LB ", 900), new MetaPart("lb", 950), new MetaPart("", 4), new MetaPart(new string('x', 120), 7),
        ]);

        parts.Count.ShouldBe(2);
        parts[0].ShouldBe(new MetaPart("LB", 950));
        (parts[1].Key.Length, parts[1].Value).ShouldBe((SocialAnalyticsRules.PartKeyLength, 7));
    }

    [Fact]
    public void Every_split_and_audience_is_asked_once()
    {
        SocialAnalyticsRules.InstagramBreakdowns.Select(b => (b.Metric, b.Dimension)).ShouldBeUnique();
        SocialAnalyticsRules.InstagramAudiences.Select(a => a.Audience).ShouldBeUnique();
        SocialAnalyticsRules.AudienceSplits.Select(a => a.Dimension).ShouldBeUnique();
        SocialAnalyticsRules.PageAudiences.Select(a => a.Dimension).ShouldBeUnique();
    }
}
