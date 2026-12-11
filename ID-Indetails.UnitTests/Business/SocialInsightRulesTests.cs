using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Enums;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class SocialInsightRulesTests
{
    private static SocialReadingPoint At(int age, long? reach) => new(age, reach, null, 0);

    [Theory]
    [InlineData(0, SocialConfidence.NotEnough)]
    [InlineData(4, SocialConfidence.NotEnough)]
    [InlineData(5, SocialConfidence.EarlySignal)]
    [InlineData(14, SocialConfidence.EarlySignal)]
    [InlineData(15, SocialConfidence.Reliable)]
    public void A_comparison_is_trusted_by_how_many_posts_stand_behind_it(int sample, SocialConfidence confidence)
        => SocialInsightRules.Confidence(sample).ShouldBe(confidence);

    [Fact]
    public void The_median_is_the_middle_so_one_post_that_went_everywhere_doesn_t_bend_it()
    {
        SocialInsightRules.Median(new long[] { 100, 120, 90000 }).ShouldBe(120);
        SocialInsightRules.Median(new long[] { 100, 201 }).ShouldBe(151);
        SocialInsightRules.Median(Array.Empty<long>()).ShouldBeNull();
        SocialInsightRules.Median(new[] { 2.5m, 4m, 3m, 10m }).ShouldBe(3.5m);
        SocialInsightRules.Median(Array.Empty<decimal>()).ShouldBeNull();
    }

    [Fact]
    public void The_interaction_rate_needs_a_reach_and_a_missing_one_is_never_zero()
    {
        SocialInsightRules.InteractionRate(24, 120).ShouldBe(20m);
        SocialInsightRules.InteractionRate(1, 3).ShouldBe(33.33m);
        SocialInsightRules.InteractionRate(0, 120).ShouldBe(0m);
        SocialInsightRules.InteractionRate(24, null).ShouldBeNull();
        SocialInsightRules.InteractionRate(24, 0).ShouldBeNull();
    }

    [Fact]
    public void A_figure_moves_against_the_span_before_only_when_there_is_one()
    {
        SocialInsightRules.ChangePercent(150, 120).ShouldBe(25m);
        SocialInsightRules.ChangePercent(90, 120).ShouldBe(-25m);
        SocialInsightRules.ChangePercent(90, 0).ShouldBeNull();
        SocialInsightRules.ChangePercent(90, null).ShouldBeNull();
        SocialInsightRules.ChangePercent(null, 120).ShouldBeNull();
    }

    [Fact]
    public void The_span_before_is_as_long_and_ends_the_day_before()
        => SocialInsightRules.Previous(new DateOnly(2026, 12, 5), new DateOnly(2026, 12, 11)).ShouldBe((new DateOnly(2026, 11, 28), new DateOnly(2026, 12, 4)));

    [Fact]
    public void Where_a_post_stood_at_an_age_is_its_last_reading_by_then()
    {
        IReadOnlyList<SocialReadingPoint> readings = [At(0, 40), At(2, 90), At(6, 140), At(9, 150)];

        SocialInsightRules.At(readings, 3)!.Reach.ShouldBe(90);
        SocialInsightRules.At(readings, 7)!.Reach.ShouldBe(140);
        // it hasn't lived 20 days yet, so it says nothing about day 20
        SocialInsightRules.At(readings, 20).ShouldBeNull();
        SocialInsightRules.At([], 3).ShouldBeNull();
        // a settled post is old enough for any age
        SocialInsightRules.At([At(1, 50), At(30, 400)], 200)!.Reach.ShouldBe(400);
        // one only read once it was old has nothing to say of its first days
        SocialInsightRules.At([At(30, 400)], 3).ShouldBeNull();
    }

    [Fact]
    public void What_is_usual_is_the_median_of_the_posts_old_enough_to_say()
    {
        IReadOnlyList<IReadOnlyList<SocialReadingPoint>> peers =
        [
            [At(7, 100)], [At(7, 200)], [At(3, 250), At(8, 300)], [At(7, null)], [At(2, 5000)],
        ];

        // the young one and the one with no reach don't count
        SocialInsightRules.Usual(peers, 7).ShouldBe(new SocialUsual(200, 3));
        SocialInsightRules.Usual([], 7).ShouldBe(new SocialUsual(null, 0));
    }

    [Fact]
    public void A_post_is_set_against_its_usual_only_when_enough_posts_say_what_usual_is()
    {
        SocialInsightRules.AgainstUsual(360, new SocialUsual(200, 5)).ShouldBe(1.8m);
        SocialInsightRules.AgainstUsual(360, new SocialUsual(200, 4)).ShouldBeNull();
        SocialInsightRules.AgainstUsual(null, new SocialUsual(200, 9)).ShouldBeNull();
        SocialInsightRules.AgainstUsual(360, new SocialUsual(0, 9)).ShouldBeNull();
        SocialInsightRules.AgainstUsual(360, new SocialUsual(null, 0)).ShouldBeNull();
    }

    [Theory]
    [InlineData(1, 3.0, SocialStanding.Settling)]
    [InlineData(2, null, SocialStanding.Unknown)]
    [InlineData(5, 1.25, SocialStanding.Above)]
    [InlineData(5, 1.24, SocialStanding.Usual)]
    [InlineData(5, 0.81, SocialStanding.Usual)]
    [InlineData(5, 0.8, SocialStanding.Below)]
    public void A_post_stands_above_at_or_below_its_usual_once_it_has_settled_a_little(int age, double? ratio, SocialStanding standing)
        => SocialInsightRules.Standing(age, ratio is null ? null : (decimal)ratio.Value).ShouldBe(standing);

    [Fact]
    public void Reach_over_a_span_is_the_platform_s_own_count_or_the_average_day_never_a_sum()
    {
        IReadOnlyList<long?> days = [100, null, 300];

        SocialInsightRules.Reach(7, days, 520, 1400).ShouldBe((520, SocialReachKind.Period));
        SocialInsightRules.Reach(28, days, 520, 1400).ShouldBe((1400, SocialReachKind.Period));
        // any other span, or a platform that gives no such count: the average of the days read
        SocialInsightRules.Reach(30, days, 520, 1400).ShouldBe((200, SocialReachKind.DailyAverage));
        SocialInsightRules.Reach(7, days, null, null).ShouldBe((200, SocialReachKind.DailyAverage));
        SocialInsightRules.Reach(7, [null, null], null, null).ShouldBe((null, SocialReachKind.DailyAverage));
    }

    [Fact]
    public void Counts_of_events_are_added_up_and_days_not_read_are_not_zeros()
    {
        SocialInsightRules.Sum([100, null, 300]).ShouldBe(400);
        SocialInsightRules.Sum([null, null]).ShouldBeNull();
        SocialInsightRules.Sum([0, null]).ShouldBe(0);
    }

    [Fact]
    public void Figures_read_more_than_two_days_ago_are_said_to_be_old()
    {
        var now = new DateTime(2026, 12, 11, 9, 0, 0, DateTimeKind.Utc);

        SocialInsightRules.IsStale(now.AddDays(-2).AddMinutes(-1), now).ShouldBeTrue();
        SocialInsightRules.IsStale(now.AddDays(-2), now).ShouldBeFalse();
        SocialInsightRules.IsStale(null, now).ShouldBeFalse();
    }

    [Fact]
    public void Peers_are_the_same_account_and_format_never_boosted_and_never_the_post_itself()
    {
        var peers = new SocialPeers(
        [
            new SocialPeer(1, 10, SocialItemFormat.Reel, false, [At(7, 100)]),
            new SocialPeer(2, 10, SocialItemFormat.Reel, false, [At(7, 300)]),
            new SocialPeer(3, 10, SocialItemFormat.Reel, true, [At(7, 9000)]),
            new SocialPeer(4, 10, SocialItemFormat.Picture, false, [At(7, 7000)]),
            new SocialPeer(5, 11, SocialItemFormat.Reel, false, [At(7, 8000)]),
        ]);

        peers.Usual(10, SocialItemFormat.Reel, null, 7).ShouldBe(new SocialUsual(200, 2));
        peers.Usual(10, SocialItemFormat.Reel, 2, 7).ShouldBe(new SocialUsual(100, 1));
        peers.Usual(12, SocialItemFormat.Story, null, 7).ShouldBe(new SocialUsual(null, 0));
    }
}
