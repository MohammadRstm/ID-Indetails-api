using ID_Indetails.api.Business.Reports;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class MonthlyReportRulesTests
{
    private static readonly DateTime Sep1 = new(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc);

    private static MonthlyFacts Facts(decimal earned = 1_200_000m, decimal overhead = 1_000m) => new(
        new DateOnly(2026, 11, 1),
        Revenue: 1_306_221m, PrevRevenue: 1_397_386m, NetProfit: 422_975m, PrevNetProfit: 447_347m,
        TrendRevenue: 13_078_000m, TrendNetProfit: 1_790_000m,
        LeadBusiness: "Execution", LeadShare: 0.947m, LeadMargin: 0.354m, LeadPrevMargin: 0.226m,
        Earned: earned, DesignCollected: 68_649m, DesignInvoiced: 274_147m,
        Outstanding: 272_153m, Overdue: 207_802m, OverdueCount: 8, OldestOverdueDays: 46, OverdueProjects: ["HHPM Villa", "ZS House", "AQA Riyadh"],
        NotYetInvoiced: 515_867m, LoggedMinutes: 79_020, ExpectedMinutes: 88_200, OvertimeMinutes: 240,
        YearRevenue: 11_617_000m, YearNetProfit: 1_349_801m,
        LossMonths: [new DateOnly(2026, 2, 1), new DateOnly(2026, 5, 1)], LosingProjects: 2, Overhead: overhead, HasUnconverted: false);

    [Fact]
    public void Progress_at_an_instant_is_the_furthest_it_had_come_before_it()
    {
        // 45% drops to 30% when requirements are added, then climbs to 60%
        IReadOnlyList<(DateTime, decimal)> points = [(Sep1, 20), (Sep1.AddDays(10), 45), (Sep1.AddDays(20), 30), (Sep1.AddDays(40), 60)];

        MonthlyReportRules.ProgressAt(points, Sep1).ShouldBe(0);
        MonthlyReportRules.ProgressAt(points, Sep1.AddDays(1)).ShouldBe(20);
        MonthlyReportRules.ProgressAt(points, Sep1.AddDays(30)).ShouldBe(45);
        MonthlyReportRules.ProgressAt(points, Sep1.AddDays(60)).ShouldBe(60);
    }

    [Fact]
    public void A_project_earns_its_value_times_how_far_past_its_furthest_progress_it_moved()
    {
        IReadOnlyList<(DateTime, decimal)> points = [(Sep1, 45), (Sep1.AddDays(10), 30), (Sep1.AddDays(40), 60)];

        MonthlyReportRules.Earned(200_000m, 20, 45).ShouldBe(50_000m);
        // the drop to 30% in the month earns nothing back, and the climb to 45% isn't counted twice
        MonthlyReportRules.Earned(200_000m, MonthlyReportRules.ProgressAt(points, Sep1.AddDays(1)), MonthlyReportRules.ProgressAt(points, Sep1.AddDays(30))).ShouldBe(0);
        MonthlyReportRules.Earned(200_000m, MonthlyReportRules.ProgressAt(points, Sep1.AddDays(30)), MonthlyReportRules.ProgressAt(points, Sep1.AddDays(60))).ShouldBe(30_000m);
    }

    [Fact]
    public void The_findings_say_the_profit_who_carried_the_month_and_what_is_owed()
    {
        var lines = MonthlyReportRules.Insights(Facts());

        lines[0].ShouldBe("Net profit of $423k, a 32.4% net margin: down 5.4% on the month before ($447k), above the 13.7% average margin of the last months.");
        lines[1].ShouldBe("Execution brought in 95% of the revenue, at a 35.4% margin (22.6% the month before).");
        lines[2].ShouldStartWith("Cash and work kept pace");
        lines[3].ShouldBe("Design collected $69k and invoiced $274k; $208k is overdue across 8 invoices (76% of what clients owe), the oldest 46 days.");
        lines[4].ShouldBe("The Design team logged 89.6% of its expected hours (1,317 h of 1,470 h), with 4 h of overtime.");
        lines[5].ShouldBe("Year to date: $11.62M revenue and $1.35M net profit (11.6%). 2 months closed at a loss on a cash basis (Feb, May).");
    }

    [Fact]
    public void Earned_beside_collected_says_which_way_the_gap_goes()
    {
        MonthlyReportRules.Insights(Facts(earned: 2_000_000m))[2].ShouldStartWith("The projects moved further than clients paid");
        MonthlyReportRules.Insights(Facts(earned: 500_000m))[2].ShouldStartWith("Clients paid ahead of the work");
    }

    [Fact]
    public void The_watch_list_names_the_follow_ups()
    {
        MonthlyReportRules.Watch(Facts(overhead: 0)).ShouldBe(
        [
            "Chase the 8 overdue invoices ($208k), starting with HHPM Villa and ZS House.",
            "$516k of agreed Design work isn't invoiced yet.",
            "2 projects cost more this month than they brought in: see the projects table.",
            "No overhead was counted this month: check the company's recurring costs are entered.",
        ]);
    }
}
