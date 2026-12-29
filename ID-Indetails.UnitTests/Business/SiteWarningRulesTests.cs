using ID_Indetails.api.Business.Execution;
using ID_Indetails.api.Enums;
using Shouldly;
using Item = ID_Indetails.api.Business.Execution.SiteWarningRules.Item;
using Warning = ID_Indetails.api.Business.Execution.SiteWarningRules.Warning;

namespace ID_Indetails.UnitTests.Business;

public class SiteWarningRulesTests
{
    private static readonly DateOnly Today = new(2027, 1, 20);
    private static readonly DateOnly FarOff = Today.AddDays(90);

    private static IReadOnlyList<Warning> Of(params Item[] items) => SiteWarningRules.Of(50, FarOff, items, Today);

    /// <summary>An item on plan that something was said of today, due in so many days.</summary>
    private static Item Due(int inDays, byte pct = 95) => new(1, pct, Today.AddDays(-30), Today.AddDays(inDays), Today);

    [Theory]
    [InlineData(8, null, 0)]
    [InlineData(7, SiteWarningKind.DeadlineNear, 7)]
    [InlineData(0, SiteWarningKind.DeadlineNear, 0)]
    [InlineData(-1, SiteWarningKind.DeadlinePassed, 1)]
    [InlineData(-30, SiteWarningKind.DeadlinePassed, 30)]
    public void A_deadline_is_near_from_7_days_before_and_passed_from_the_day_after(int inDays, SiteWarningKind? kind, int days)
    {
        var expected = kind is { } k ? new[] { new Warning(k, 1, Today.AddDays(inDays), days) } : [];
        Of(Due(inDays)).ShouldBe(expected);
        // the site's own reads the same
        SiteWarningRules.Of(95, Today.AddDays(inDays), [], Today).ShouldBe(expected.Select(w => w with { ItemId = null }));
    }

    [Fact]
    public void What_is_done_needs_no_warning()
    {
        Of(new Item(1, 100, Today.AddDays(-30), Today.AddDays(-5), Today.AddDays(-20))).ShouldBeEmpty();
        SiteWarningRules.Of(100, Today.AddDays(-5), [], Today).ShouldBeEmpty();
        SiteWarningRules.Of(0, null, [], Today).ShouldBeEmpty();
    }

    [Fact]
    public void An_item_due_with_its_site_is_covered_by_the_site_s_deadline()
    {
        var site = SiteWarningRules.Of(60, Today.AddDays(5), [Due(5), Due(3) with { Id = 2 }], Today);
        site.ShouldBe([
            new Warning(SiteWarningKind.DeadlineNear, null, Today.AddDays(5), 5),
            new Warning(SiteWarningKind.DeadlineNear, 2, Today.AddDays(3), 3),
        ]);
    }

    [Fact]
    public void An_item_20_points_under_its_plan_is_behind_until_its_deadline()
    {
        // half of its 40 days are gone
        var item = new Item(1, 30, Today.AddDays(-20), Today.AddDays(19), Today);
        Of(item).ShouldBe([new Warning(SiteWarningKind.Behind, 1, Today.AddDays(19), 19)]);
        Of(item with { ProgressPct = 31 }).ShouldBeEmpty();
        // once late, that is what is said
        Of(item with { Deadline = Today.AddDays(-1) }).Single().Kind.ShouldBe(SiteWarningKind.DeadlinePassed);
    }

    [Fact]
    public void An_item_under_way_that_nothing_was_said_of_for_7_days_is_quiet()
    {
        var item = new Item(1, 10, Today.AddDays(-30), FarOff.AddDays(300), Today.AddDays(-7));
        Of(item).ShouldBe([new Warning(SiteWarningKind.Quiet, 1, Today.AddDays(-7), 7)]);
        Of(item with { LastSaidOn = Today.AddDays(-6) }).ShouldBeEmpty();
        // it counts from the day it should have started, when nothing was said since
        Of(item with { Start = Today.AddDays(-6), LastSaidOn = Today.AddDays(-20) }).ShouldBeEmpty();
        Of(item with { Start = Today.AddDays(-8), LastSaidOn = Today.AddDays(-20) }).Single().Days.ShouldBe(8);
        // not under way yet
        Of(item with { Start = null }).ShouldBeEmpty();
        Of(item with { Start = Today.AddDays(3) }).ShouldBeEmpty();
    }

    [Fact]
    public void A_warning_s_key_changes_with_its_day_and_fits_its_column()
    {
        SiteWarningRules.KeyOf(9, SiteWarningKind.DeadlineNear, null, Today).ShouldBe("site-9-deadlinenear-2027-01-20");
        SiteWarningRules.KeyOf(9, SiteWarningKind.Quiet, 4, Today).ShouldBe("work-item-4-quiet-2027-01-20");
        SiteWarningRules.KeyOf(long.MaxValue, SiteWarningKind.DeadlinePassed, long.MaxValue, Today).Length.ShouldBeLessThanOrEqualTo(64);
    }
}
