using ID_Indetails.api.Business.Payroll;
using ID_Indetails.api.Business.WorkEntries;
using ID_Indetails.api.Business.WorkingTime;
using Shouldly;
using Work = ID_Indetails.api.Business.Payroll.Overtime.Work;

namespace ID_Indetails.UnitTests.Business;

/// <summary>
/// December 2026, Monday to Friday 9 to 5 with a 60-minute paid break that counts: 23 days of 8 hours, 7 of them logged.
/// </summary>
public class RefusalEffectTests
{
    private static readonly DateOnly December = new(2026, 12, 1);
    private static readonly DateOnly Monday = new(2026, 12, 7);

    // 12.50 an hour
    private static readonly SalaryCalculator.PayTerms Salary = new(new(2026, 1, 1), 2300m, "USD", 12.5m);

    private static readonly PersonCalendar Calendar = new([new PersonCalendar.Policy(new(2026, 1, 1), 62, 540, 1020, 60, 1.5m)], []);

    /// <summary>9 to 4 on every working day before <paramref name="today"/>; each entry's id is its day.</summary>
    private static SalaryCalculator.Input Month(DateOnly today)
        => new(December, today, new(2026, 1, 1), true, [Salary], Calendar,
            HoursLedger.Days(December, December.AddMonths(1))
                .Where(d => d < today && Calendar.HoursOn(d) is not null)
                .Select(d => new Work(d.Day, d, 540, 420))
                .ToList(),
            []);

    private static Dictionary<long, IReadOnlyList<Work>> Kept(params Work[] pieces) => new() { [Monday.Day] = pieces };

    [Theory]
    [InlineData("2027-01-10")]
    [InlineData("2026-12-08")]
    public void An_hour_refused_takes_its_break_and_leaves_the_month_an_hour_short(string today)
    {
        // a month still running is worked out as if its remaining days were worked in full
        var (before, after) = RefusalEffect.Of(Month(DateOnly.Parse(today)), Monday, Kept(new Work(Monday.Day, Monday, 540, 360)));

        before.ShouldBe(new RefusalEffect.Figures(480, 0, 2300m, "USD"));
        // 6 of the 7 required hours carry 51 of the 60 minutes' break; the company pays the rest of it
        after.ShouldBe(new RefusalEffect.Figures(411, 60, 2287.5m, "USD"));
    }

    [Fact]
    public void Where_the_part_is_cut_makes_no_difference()
    {
        var (_, after) = RefusalEffect.Of(Month(new(2027, 1, 10)), Monday, Kept(new Work(Monday.Day, Monday, 540, 120), new Work(-1, Monday, 720, 240)));

        after.DayMinutes.ShouldBe(411);
        after.ShortMinutes.ShouldBe(60);
    }

    [Fact]
    public void A_whole_day_refused_costs_the_whole_day()
    {
        var (_, after) = RefusalEffect.Of(Month(new(2027, 1, 10)), Monday, Kept());

        after.ShouldBe(new RefusalEffect.Figures(0, 480, 2200m, "USD"));
    }

    [Fact]
    public void Someone_with_no_salary_has_no_pay_to_show()
    {
        var (_, after) = RefusalEffect.Of(Month(new(2027, 1, 10)) with { PayHistory = [] }, Monday, Kept());

        after.Pay.ShouldBeNull();
        after.ShortMinutes.ShouldBe(480);
    }
}
