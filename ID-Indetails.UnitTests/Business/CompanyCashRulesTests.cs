using ID_Indetails.api.Business.Reports;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class CompanyCashRulesTests
{
    private static CashMonth Month(int month, decimal designPayments = 0, decimal supervision = 0, decimal salaries = 0, decimal office = 0,
        decimal oneOffs = 0, decimal advances = 0, decimal takenOut = 0)
        => new(new DateOnly(2027, month, 1), designPayments, supervision, 0, 0, salaries, office, oneOffs, advances, 0, takenOut);

    private static CashBook Book(decimal opening, params CashMonth[] months)
        => new(2027, opening, true, "2026's closing", months, CompanyCashRules.Categories(months, [("Rent & utilities", 1_315m * months.Length)], []), [], []);

    [Fact]
    public void A_past_year_counts_whole_and_this_year_runs_to_the_end_of_last_month()
    {
        var today = new DateOnly(2027, 5, 14);

        CompanyCashRules.Through(2026, today).ShouldBe(new DateOnly(2026, 12, 31));
        CompanyCashRules.Through(2027, today).ShouldBe(new DateOnly(2027, 4, 30));
        CompanyCashRules.Through(2027, new DateOnly(2027, 1, 20)).ShouldBeNull();
        CompanyCashRules.Through(2028, today).ShouldBeNull();
    }

    [Fact]
    public void A_year_starts_with_the_one_set_by_hand_else_last_years_closing()
    {
        CompanyCashRules.Opening(-24_819m, 5_000m).ShouldBe(-24_819m);
        CompanyCashRules.Opening(null, 5_000m).ShouldBe(5_000m);
        CompanyCashRules.Opening(null, null).ShouldBeNull();
    }

    [Fact]
    public void Money_in_less_money_out_carries_the_balance_month_to_month()
    {
        var book = Book(-24_819m,
            Month(1, designPayments: 7_000m, supervision: 24_950m, salaries: 200m, office: 1_315m, oneOffs: 19_356m, advances: 200m),
            Month(2, supervision: 10_000m, salaries: 6_000m, office: 1_315m));

        book.Months[0].In.ShouldBe(31_950m);
        book.Months[0].Out.ShouldBe(21_071m);
        book.Balances.ShouldBe([-13_940m, -11_255m]);
        book.Closing.ShouldBe(-11_255m);
    }

    [Fact]
    public void Where_the_money_went_puts_the_biggest_first_and_joins_a_category_used_by_overhead_and_one_offs()
    {
        var months = new[] { Month(1, salaries: 6_000m, advances: 200m) };

        var lines = CompanyCashRules.Categories(months, [("Rent & utilities", 900m), ("Rent & utilities", 265m)], [("Freelance", 1_000m), ("Rent & utilities", 50m)]);

        lines.Select(l => (l.Name, l.Amount)).ShouldBe([("Salaries", 6_000m), ("Rent & utilities", 1_215m), ("Freelance", 1_000m), ("Salary advances", 200m)]);
    }

    [Fact]
    public void The_findings_say_how_cash_moved_its_lowest_point_and_what_took_the_most()
    {
        var lines = CompanyCashRules.Insights(Book(-24_819m,
            Month(1, supervision: 24_950m, salaries: 6_000m, office: 1_315m, takenOut: 18_000m),
            Month(2, designPayments: 30_000m, salaries: 6_000m, office: 1_315m)));

        lines[0].ShouldBe("Cash grew by $22,320 over January to February 2027.");
        lines[1].ShouldBe("The balance was below zero at its lowest: -$25,184 at the end of January.");
        lines[2].ShouldBe("Money taken out took the most: $18,000, 55% of all the money out.");
        lines[3].ShouldBe("1 of 2 months paid out more than came in.");
    }

    [Fact]
    public void The_opening_can_be_set_from_the_first_year_to_next_year_and_always_with_a_reason()
    {
        var today = new DateOnly(2026, 12, 10);

        CompanyCashRules.CheckYear(2026, today).ShouldNotBeNull();
        CompanyCashRules.CheckYear(2027, today).ShouldBeNull();
        CompanyCashRules.CheckYear(2028, today).ShouldNotBeNull();
        CompanyCashRules.CheckReason(" ").ShouldNotBeNull();
        CompanyCashRules.CheckReason(new string('x', 301)).ShouldNotBeNull();
        CompanyCashRules.CheckReason("Worked out by the accountant").ShouldBeNull();
    }

    [Fact]
    public void An_adjustment_is_not_zero_and_dated_from_the_first_year_to_today()
    {
        var today = new DateOnly(2027, 3, 10);

        CompanyCashRules.CheckAdjustment(0, today, today).ShouldNotBeNull();
        CompanyCashRules.CheckAdjustment(5_000m, new DateOnly(2026, 12, 31), today).ShouldNotBeNull();
        CompanyCashRules.CheckAdjustment(5_000m, today.AddDays(1), today).ShouldNotBeNull();
        CompanyCashRules.CheckAdjustment(-5_000m, today, today).ShouldBeNull();
    }
}
