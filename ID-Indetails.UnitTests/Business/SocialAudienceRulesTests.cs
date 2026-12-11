using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Enums;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class SocialAudienceRulesTests
{
    [Fact]
    public void The_largest_places_come_first_each_with_its_share_of_the_places_listed()
    {
        var top = SocialAudienceRules.Top([("AE", 300), ("LB", 1800), ("FR", 0), ("SA", 900)], take: 2);
        top.ShouldBe([new SocialShare("LB", 1800, 60m), new SocialShare("SA", 900, 30m)]);
        SocialAudienceRules.Top([]).ShouldBeEmpty();
    }

    [Fact]
    public void Ages_are_bands_split_by_gender_youngest_first_and_a_gender_not_named_is_unknown()
    {
        var bands = SocialAudienceRules.AgeBands([("25-34.F", 60), ("18-24.M", 10), ("25-34.M", 20), ("25-34.U", 5), ("65+.F", 5), ("nothing", 40)]);
        bands.ShouldBe(
        [
            new SocialAgeBand("18-24", 0, 10, 0, 10m),
            new SocialAgeBand("25-34", 60, 20, 5, 85m),
            new SocialAgeBand("65+", 5, 0, 0, 5m),
        ]);
    }

    [Fact]
    public void Followers_against_the_rest_need_both_sides_and_a_missing_one_is_never_zero()
    {
        SocialAudienceRules.Split(700, 1200).ShouldBe(new SocialFollowSplit(700, 1200, 63.2m));
        SocialAudienceRules.Split(700, null).ShouldBe(new SocialFollowSplit(700, null, null));
        SocialAudienceRules.Split(0, 0).NonFollowerShare.ShouldBeNull();
    }

    [Fact]
    public void Reach_over_days_is_their_average_never_their_sum()
    {
        SocialAudienceRules.DailyAverage([100, null, 301]).ShouldBe(201);
        SocialAudienceRules.DailyAverage([null, null]).ShouldBeNull();
    }

    [Fact]
    public void The_next_snapshot_is_a_week_after_the_last()
    {
        SocialAudienceRules.NextSnapshot(new DateOnly(2026, 12, 7)).ShouldBe(new DateOnly(2026, 12, 14));
        SocialAudienceRules.NextSnapshot(null).ShouldBeNull();
    }

    private static DateTime On(int day, int hour) => new(2026, 12, day, hour, 30, 0);

    [Fact]
    public void Posts_fall_into_their_weekday_and_block_of_hours_Monday_first()
    {
        // 7 December 2026 is a Monday
        var slots = SocialPublishingRules.Slots(
        [
            (On(13, 10), 1.4m), (On(7, 19), 2m), (On(7, 18), 1m), (On(14, 20), null), (On(7, 2), 0.5m),
        ]);
        slots.Select(s => (s.Weekday, s.Hour, s.Posts, s.Sample, s.MedianAgainstUsual)).ShouldBe(
        [
            (DayOfWeek.Monday, 0, 1, 1, 0.5m),
            (DayOfWeek.Monday, 18, 3, 2, 1.5m),
            (DayOfWeek.Sunday, 9, 1, 1, 1.4m),
        ]);
        slots.ShouldAllBe(s => s.Confidence == SocialConfidence.NotEnough);
    }

    [Fact]
    public void A_window_needs_at_least_an_early_signal_and_a_middle_post_no_worse_than_usual()
    {
        SocialSlot Slot(DayOfWeek day, int sample, decimal? median) => new(day, 18, sample, sample, median, SocialInsightRules.Confidence(sample));
        var windows = SocialPublishingRules.Windows(
        [
            Slot(DayOfWeek.Monday, 4, 3m),       // too few posts, however well they did
            Slot(DayOfWeek.Tuesday, 6, 0.9m),    // below usual
            Slot(DayOfWeek.Wednesday, 5, 1.2m),
            Slot(DayOfWeek.Thursday, 15, 1.6m),
            Slot(DayOfWeek.Friday, 7, 1m),
            Slot(DayOfWeek.Saturday, 9, 1.2m),
            Slot(DayOfWeek.Sunday, 5, null),
        ]);
        windows.Select(w => w.Weekday).ShouldBe([DayOfWeek.Thursday, DayOfWeek.Saturday, DayOfWeek.Wednesday]);
    }

    [Fact]
    public void Consistency_counts_weeks_from_Monday_the_longest_gap_and_posts_a_week()
    {
        SocialPublishingRules.WeekStart(new DateOnly(2026, 12, 13)).ShouldBe(new DateOnly(2026, 12, 7));
        SocialPublishingRules.WeekStart(new DateOnly(2026, 12, 7)).ShouldBe(new DateOnly(2026, 12, 7));
        SocialPublishingRules.LongestGapDays([new(2026, 12, 1), new(2026, 12, 10), new(2026, 12, 3), new(2026, 12, 3)]).ShouldBe(7);
        SocialPublishingRules.LongestGapDays([new(2026, 12, 1)]).ShouldBeNull();
        SocialPublishingRules.PostsPerWeek(9, 28).ShouldBe(2.3m);
        SocialPublishingRules.PostsPerWeek(0, 0).ShouldBe(0m);
    }
}
