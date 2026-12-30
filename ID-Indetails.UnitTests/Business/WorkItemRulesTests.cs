using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Business.Execution;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;
using Shouldly;
using Planned = ID_Indetails.api.Business.Execution.WorkItemRules.Planned;

namespace ID_Indetails.UnitTests.Business;

public class WorkItemRulesTests
{
    private static readonly DateOnly SiteStart = new(2026, 11, 1);
    private static readonly DateOnly SiteDeadline = new(2027, 3, 31);

    private static DateOnly Day(int month, int day) => new(month >= 11 ? 2026 : 2027, month, day);

    private static Planned Item(long type, DateOnly deadline, DateOnly? start = null, decimal? weight = null) => new(type, start, deadline, weight);

    private static RuleDenial? Check(params Planned[] items) => WorkItemRules.CheckItems(items, SiteStart, SiteDeadline);

    [Fact]
    public void Items_end_on_or_before_the_site_s_deadline_and_start_within_the_site()
    {
        // the site's own last day is still inside it
        Check(Item(1, SiteDeadline, SiteStart), Item(2, Day(1, 15))).ShouldBeNull();

        Check(Item(1, SiteDeadline), Item(2, SiteDeadline.AddDays(1)))!.Field.ShouldBe("items[1].deadline");
        Check(Item(1, SiteStart.AddDays(-1)))!.Field.ShouldBe("items[0].deadline");
        Check(Item(1, Day(1, 15), SiteStart.AddDays(-1)))!.Field.ShouldBe("items[0].startsOn");
        Check(Item(1, Day(1, 15), Day(1, 16)))!.Field.ShouldBe("items[0].startsOn");
        // one day's work starts and ends on it
        Check(Item(1, Day(1, 15), Day(1, 15))).ShouldBeNull();
        WorkItemRules.CheckItems([Item(1, SiteStart)], SiteStart, SiteStart.AddDays(-1))!.Field.ShouldBe("siteDeadline");
    }

    [Fact]
    public void A_site_has_at_least_one_item_and_each_work_type_once()
    {
        Check()!.Field.ShouldBe("items");
        Check(Item(1, SiteDeadline), Item(1, SiteDeadline))!.Field.ShouldBe("items");
    }

    [Fact]
    public void Weights_are_given_for_every_item_or_none_and_add_up_to_exactly_100_percent()
    {
        Check(Item(1, SiteDeadline, weight: 0.25m), Item(2, SiteDeadline, weight: 0.75m)).ShouldBeNull();
        Check(Item(1, SiteDeadline, weight: 0.25m), Item(2, SiteDeadline))!.Field.ShouldBe("items[1].weight");
        Check(Item(1, SiteDeadline, weight: 0m), Item(2, SiteDeadline, weight: 1m))!.Field.ShouldBe("items[0].weight");
        Check(Item(1, SiteDeadline, weight: 0.33333m), Item(2, SiteDeadline, weight: 0.66667m))!.Field.ShouldBe("items[0].weight");
        Check(Item(1, SiteDeadline, weight: 0.25m), Item(2, SiteDeadline, weight: 0.7499m))!.Field.ShouldBe("items");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(9)]
    public void Without_weights_the_items_share_the_site_equally_to_exactly_100_percent(int count)
    {
        var items = Enumerable.Range(1, count).Select(i => Item(i, SiteDeadline)).ToList();

        var weights = WorkItemRules.WeightsOf(items);

        weights.Count.ShouldBe(count);
        weights.Sum().ShouldBe(1);
        (weights.Max() - weights.Min()).ShouldBeLessThanOrEqualTo(0.0001m);
        WorkItemRules.AreEqual(weights).ShouldBeTrue();
        WorkItemRules.AreEqual(weights.Reverse().ToList()).ShouldBeTrue();
    }

    [Fact]
    public void Weights_set_by_hand_are_kept_and_are_not_an_equal_split()
    {
        WorkItemRules.WeightsOf([Item(1, SiteDeadline, weight: 0.3m), Item(2, SiteDeadline, weight: 0.7m)]).ShouldBe([0.3m, 0.7m]);
        WorkItemRules.AreEqual([0.3m, 0.7m]).ShouldBeFalse();
    }

    [Fact]
    public void The_site_is_its_items_by_weight_rounded_down_and_100_only_when_every_one_is_done()
    {
        WorkItemRules.Overall([(0.25m, 40), (0.75m, 80)]).ShouldBe((byte)70);
        WorkItemRules.Overall([(0.5m, 33), (0.5m, 34)]).ShouldBe((byte)33);
        // an equal split's weights are a hair under a third
        WorkItemRules.Overall([(0.3334m, 0), (0.3333m, 60), (0.3333m, 0)]).ShouldBe((byte)20);
        // 99.95% by weight, and still not done
        WorkItemRules.Overall([(0.9995m, 100), (0.0005m, 0)]).ShouldBe((byte)99);
        WorkItemRules.Overall([(0.9999m, 100), (0.0001m, 99)]).ShouldBe((byte)99);
        WorkItemRules.Overall([(0.3334m, 100), (0.3333m, 100), (0.3333m, 100)]).ShouldBe((byte)100);
        WorkItemRules.Overall([(1m, 0)]).ShouldBe((byte)0);
    }

    [Fact]
    public void The_planned_percentage_runs_evenly_from_the_start_to_the_end_of_the_deadline()
    {
        var (start, deadline) = (Day(1, 1), Day(1, 10));

        WorkItemRules.PlannedPct(null, deadline, Day(1, 5)).ShouldBeNull();
        WorkItemRules.PlannedPct(start, deadline, Day(12, 20)).ShouldBe(0);
        WorkItemRules.PlannedPct(start, deadline, start).ShouldBe(0);
        WorkItemRules.PlannedPct(start, deadline, Day(1, 6)).ShouldBe(50);
        // its last day is still a day to work
        WorkItemRules.PlannedPct(start, deadline, deadline).ShouldBe(90);
        WorkItemRules.PlannedPct(start, deadline, Day(1, 11)).ShouldBe(100);
        WorkItemRules.PlannedPct(start, deadline, Day(3, 1)).ShouldBe(100);
    }

    [Theory]
    // done is done, late or not
    [InlineData(100, 1, 11, WorkItemState.Done)]
    // the deadline itself isn't late; the day after is
    [InlineData(90, 1, 10, WorkItemState.OnTrack)]
    [InlineData(99, 1, 11, WorkItemState.Late)]
    // 50% planned: 20 points under is behind, 19 isn't
    [InlineData(30, 1, 6, WorkItemState.Behind)]
    [InlineData(31, 1, 6, WorkItemState.OnTrack)]
    // nothing done before its start
    [InlineData(0, 12, 28, WorkItemState.NotStarted)]
    [InlineData(5, 12, 28, WorkItemState.OnTrack)]
    public void An_item_stands_where_its_percentage_and_dates_say(int pct, int month, int day, WorkItemState expected)
        => WorkItemRules.StateOf((byte)pct, Day(1, 1), Day(1, 10), Day(month, day)).ShouldBe(expected);

    [Fact]
    public void An_item_with_no_start_is_never_behind_only_late()
    {
        WorkItemRules.StateOf(0, null, Day(1, 10), Day(1, 9)).ShouldBe(WorkItemState.NotStarted);
        WorkItemRules.StateOf(10, null, Day(1, 10), Day(1, 9)).ShouldBe(WorkItemState.OnTrack);
        WorkItemRules.StateOf(10, null, Day(1, 10), Day(1, 11)).ShouldBe(WorkItemState.Late);
    }

    [Fact]
    public void A_site_s_new_deadline_takes_its_items_with_it_only_when_asked()
    {
        WorkItemRules.Dated[] items = [new("Paint", Day(3, 20)), new("HVAC", Day(1, 15)), new("Furniture", Day(3, 31))];

        WorkItemRules.CheckSiteDeadline(Day(3, 31), items, moveItems: false).ShouldBeNull();
        var refused = WorkItemRules.CheckSiteDeadline(Day(3, 1), items, moveItems: false)!;
        refused.Code.ShouldBe(ErrorCodes.WorkItemsPastDeadline);
        refused.Message.ShouldContain("Paint (20 Mar 2027), Furniture (31 Mar 2027)");
        refused.Message.ShouldNotContain("HVAC");
        WorkItemRules.CheckSiteDeadline(Day(3, 1), items, moveItems: true).ShouldBeNull();

        // it can't lose its deadline while its items have theirs
        WorkItemRules.CheckSiteDeadline(null, items, moveItems: true)!.Field.ShouldBe("targetDate");
        WorkItemRules.CheckSiteDeadline(null, [], moveItems: false).ShouldBeNull();
    }

    [Fact]
    public void A_starting_figure_is_only_for_an_item_being_put_on_the_site_and_a_correction_changes_something()
    {
        WorkItemRules.CheckStartingFigure(given: true, alreadyOnSite: false, 0).ShouldBeNull();
        WorkItemRules.CheckStartingFigure(given: false, alreadyOnSite: true, 0).ShouldBeNull();
        WorkItemRules.CheckStartingFigure(given: true, alreadyOnSite: true, 2)!.Field.ShouldBe("items[2].progressPct");

        WorkItemRules.CheckCorrection(40, 35).ShouldBeNull();
        WorkItemRules.CheckCorrection(40, 40)!.Field.ShouldBe("progressPct");
    }

    [Fact]
    public void Work_on_a_site_says_which_item_and_how_far_along_it_is_and_work_on_a_project_neither()
    {
        long[] items = [4, 7];

        WorkItemRules.CheckReport(DomainCodes.Execution, items, 7, 0).ShouldBeNull();
        WorkItemRules.CheckReport(DomainCodes.Execution, items, 7, 100).ShouldBeNull();
        WorkItemRules.CheckReport(DomainCodes.Execution, items, null, 50)!.Field.ShouldBe("workItemId");
        WorkItemRules.CheckReport(DomainCodes.Execution, items, 5, 50)!.Field.ShouldBe("workItemId");
        WorkItemRules.CheckReport(DomainCodes.Execution, items, 4, null)!.Field.ShouldBe("progressPct");
        WorkItemRules.CheckReport(DomainCodes.Execution, [], 4, 50)!.Code.ShouldBe(ErrorCodes.SiteNotSetUp);

        WorkItemRules.CheckReport(DomainCodes.Design, [], null, null).ShouldBeNull();
        WorkItemRules.CheckReport(DomainCodes.Design, [], 4, null)!.Field.ShouldBe("workItemId");
        WorkItemRules.CheckReport(DomainCodes.Design, [], null, 50)!.Field.ShouldBe("progressPct");
    }

    [Fact]
    public void A_percentage_counts_from_the_end_of_the_work_or_from_when_it_was_logged_if_that_is_still_ahead()
    {
        var logged = new DateTime(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc);

        WorkItemRules.SaidAt(logged.AddHours(-5), logged).ShouldBe(logged.AddHours(-5));
        WorkItemRules.SaidAt(logged.AddHours(5), logged).ShouldBe(logged);
    }
}
