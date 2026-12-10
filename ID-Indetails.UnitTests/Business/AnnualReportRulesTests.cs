using ID_Indetails.api.Business.Reports;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class AnnualReportRulesTests
{
    private static AnnualFacts Facts(decimal? lastYearRevenue = null, decimal? lastYearNet = null) => new(
        2026, InProgress: true, To: new DateOnly(2026, 12, 8),
        Months:
        [
            new(new DateOnly(2026, 1, 1), 457_590m, 104_661m),
            new(new DateOnly(2026, 2, 1), 269_192m, -207_819m),
            new(new DateOnly(2026, 10, 1), 1_397_386m, 447_347m),
            new(new DateOnly(2026, 12, 1), 0m, 0m),
        ],
        Revenue: 11_617_000m, GrossProfit: 1_852_313m, NetProfit: 1_349_801m,
        LastYearRevenue: lastYearRevenue, LastYearNetProfit: lastYearNet,
        Businesses: [new("Design", 1_100_000m, 800_000m, null), new("Execution", 10_517_000m, 1_052_313m, null)],
        Earned: 11_000_000m, TopProject: ("One Independence", 497_925m), LosingProjects: 2,
        LoggedMinutes: 600_000, ExpectedMinutes: 660_000, Overdue: 207_802m, OverdueCount: 8, NotYetInvoiced: 515_867m);

    [Fact]
    public void A_year_in_progress_is_named_to_date()
    {
        AnnualReportRules.Name(2026, true).ShouldBe("2026 to date");
        AnnualReportRules.Name(2025, false).ShouldBe("2025");
    }

    [Fact]
    public void The_findings_say_the_year_its_best_and_weakest_months_and_who_carried_it()
    {
        var lines = AnnualReportRules.Insights(Facts());

        lines[0].ShouldBe("In 2026 so far (to Dec 8) the company collected $11.62M and kept $1.35M after every cost, a 11.6% net margin. The app has too few figures for 2025 to compare with.");
        lines[1].ShouldBe("The best month was October ($447k net) and the weakest February (-$208k). 1 of 3 months closed at a loss on a cash basis, when costs landed before payments.");
        lines[2].ShouldBe("Execution brought in 91% of the revenue and 57% of the gross profit.");
        lines[3].ShouldStartWith("Over the year, cash and work kept pace");
        lines[4].ShouldBe("The most profitable project was One Independence, which left $498k. 2 projects cost more than they brought in.");
        lines[5].ShouldBe("The Design team logged 90.9% of its expected hours over the year (10,000 h of 11,000 h).");
    }

    [Fact]
    public void Last_year_is_compared_only_when_the_app_has_revenue_for_most_of_its_months()
    {
        AnnualReportRules.Comparable([true, true, true, false]).ShouldBeTrue();
        AnnualReportRules.Comparable([false, false, false, false, false, false, false, false, false, false, true, true]).ShouldBeFalse();
        AnnualReportRules.Comparable([]).ShouldBeFalse();
    }

    [Fact]
    public void With_last_year_in_the_app_the_year_is_compared_with_the_same_span()
    {
        AnnualReportRules.Insights(Facts(lastYearRevenue: 10_000_000m, lastYearNet: 900_000m))[0]
            .ShouldEndWith("Revenue is up 16.2% on the same span of 2025, when net profit was $900k.");
    }

    [Fact]
    public void The_follow_ups_name_what_is_owed_and_the_losing_projects()
    {
        AnnualReportRules.FollowUps(Facts()).ShouldBe(
        [
            "8 invoices are overdue ($208k).",
            "$516k of agreed Design work isn't invoiced yet.",
            "Look at the 2 projects that lost money over the year: see the projects table.",
        ]);
    }
}
