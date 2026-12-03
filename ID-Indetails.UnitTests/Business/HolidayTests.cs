using ID_Indetails.api.Business.Company;
using ID_Indetails.api.Business.Pay;
using ID_Indetails.api.Business.Payroll;
using ID_Indetails.api.Business.WorkingTime;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;
using Shouldly;
using Work = ID_Indetails.api.Business.Payroll.Overtime.Work;

namespace ID_Indetails.UnitTests.Business;

/// <summary>
/// Company holidays (decided 2 December 2026): a paid day off for Design employees, a company cost. A 9 to 5 with a paid
/// hour of break, Monday to Friday; December 2026 has 23 working days (184 hours), and Friday 25 December is a holiday.
/// </summary>
public class HolidayTests
{
    private const byte MondayToFriday = 62;
    private static readonly DateOnly December = new(2026, 12, 1);
    private static readonly DateOnly Today = new(2027, 1, 10);
    private static readonly DateOnly Christmas = new(2026, 12, 25);
    private static readonly DateOnly Saturday = new(2026, 12, 26);
    private static readonly IReadOnlySet<DateOnly> Holidays = new HashSet<DateOnly> { Christmas, Saturday };

    private static readonly PersonCalendar.Policy Week = new(new(2026, 11, 1), MondayToFriday, 540, 1020, 60, 1.5m, 184);
    private static readonly PersonCalendar Calendar = new([Week], [], new Dictionary<DateOnly, string> { [Christmas] = "Christmas", [Saturday] = "Christmas" });
    private static readonly PersonCalendar WithoutHolidays = new([Week], []);

    // 1,840 a month: 10 an hour over 184 hours
    private static readonly SalaryCalculator.PayTerms Monthly = new(new(2026, 1, 1), 1840m, "USD", 10m);

    [Fact]
    public void Holidays_start_in_November_2026_and_a_day_belongs_to_one_holiday()
    {
        HolidayRules.Check([new(2026, 11, 1)], []).ShouldBeNull();
        HolidayRules.Check([new(2026, 10, 31)], [])!.Code.ShouldBe(ErrorCodes.HolidayTooEarly);
        HolidayRules.Check([Christmas], [Christmas])!.Code.ShouldBe(ErrorCodes.HolidayDayTaken);
    }

    [Fact]
    public void A_holiday_expects_nothing_but_the_month_still_pays_it_at_the_same_hourly_rate()
    {
        Calendar.WorkingHoursOn(Christmas).ShouldBeNull();
        Calendar.HoursOn(Christmas).ShouldNotBeNull();
        Calendar.HolidayOn(Christmas).ShouldBe("Christmas");
        Calendar.WorkingHoursOn(new(2026, 12, 24)).ShouldNotBeNull();

        PayRules.HourlyRate(1840m, December, Calendar).ShouldBe(PayRules.HourlyRate(1840m, December, WithoutHolidays));
        PayRules.HourlyRate(1840m, December, Calendar).ShouldBe(10m);
    }

    [Fact]
    public void A_month_s_holidays_are_one_paid_day_excuse()
    {
        var excuse = HolidayRules.ExcuseIn(December, Holidays)!;

        excuse.Days.ShouldBe([Christmas, Saturday]);
        excuse.IsPaid.ShouldBeTrue();
        excuse.Holiday.ShouldBeTrue();
        HolidayRules.ExcuseIn(new(2026, 11, 1), Holidays).ShouldBeNull();
    }

    [Fact]
    public void A_holiday_stands_in_for_time_off_and_excuses_on_its_days()
    {
        var timeOff = new SalaryCalculator.Excuse(ExcuseKind.Days, null, [new(2026, 12, 24), Christmas, new(2026, 12, 28)], IsPaid: false, TimeOff: true);

        HolidayRules.WithoutHolidays(timeOff, Holidays).Days.ShouldBe([new(2026, 12, 24), new(2026, 12, 28)]);
        HolidayRules.CheckExcuse([Christmas], Holidays)!.Code.ShouldBe(ErrorCodes.ExcuseOnHoliday);
        HolidayRules.CheckExcuse([new(2026, 12, 24)], Holidays).ShouldBeNull();
    }

    [Fact]
    public void Hours_wait_for_approval_only_on_a_holiday_the_person_works()
    {
        var periods = HolidayRules.PeriodsOn([new(2026, 12, 24), Christmas, Saturday], Holidays, d => Calendar.HoursOn(d) is not null);

        periods.ShouldHaveSingleItem().FirstDay.ShouldBe(Christmas);
        periods[0].IsOff(Christmas).ShouldBeTrue();
    }

    [Fact]
    public void Nobody_is_reminded_of_hours_on_a_holiday()
    {
        var employment = new Employment([new Employment.Period(new(2026, 1, 1), null)]);

        MissedHours.Check(Christmas, Calendar, employment, [], 0).ShouldBeNull();
        MissedHours.Check(new(2026, 12, 24), Calendar, employment, [], 0).ShouldNotBeNull();
    }

    [Fact]
    public void A_holiday_is_paid_counts_toward_the_threshold_and_is_paid_leave()
    {
        var input = Input(FullDaysBut(Christmas), [HolidayRules.ExcuseIn(December, Holidays)!]);
        var pay = SalaryCalculator.Calculate(input)!;

        pay.Ledger!.Short.ShouldBe(0);
        pay.Total.ShouldBe(1840m);
        // 22 days of 8h worked + the holiday's 8h
        pay.CountedMinutes.ShouldBe(184 * 60);
        SalaryCalculator.PaidLeavePay(input, pay).ShouldBe(80m);
    }

    [Fact]
    public void Unpaid_time_off_over_a_holiday_never_deducts_the_holiday()
    {
        var timeOff = new SalaryCalculator.Excuse(ExcuseKind.Days, null, [new(2026, 12, 24), Christmas, new(2026, 12, 28)], IsPaid: false, TimeOff: true);
        var work = FullDaysBut(new(2026, 12, 24), Christmas, new(2026, 12, 28));
        var pay = SalaryCalculator.Calculate(Input(work, [HolidayRules.WithoutHolidays(timeOff, Holidays), HolidayRules.ExcuseIn(December, Holidays)!]))!;

        // Thursday and Monday unpaid, 8h each at 10 an hour; Christmas paid
        pay.Deduction.ShouldBe(160m);
        pay.Total.ShouldBe(1680m);
    }

    [Fact]
    public void Hours_on_a_holiday_approved_as_overtime_are_paid_on_top_past_the_threshold()
    {
        var work = FullDaysBut(Christmas).Append(new Work(500, Christmas, 540, 240, AllOvertime: true)).ToList();
        var pay = SalaryCalculator.Calculate(Input(work, [HolidayRules.ExcuseIn(December, Holidays)!]))!;

        pay.CountedMinutes.ShouldBe(188 * 60);
        pay.OvertimePaidMinutes.ShouldBe(240);
        pay.OvertimePay.ShouldBe(60m);
    }

    private static SalaryCalculator.Input Input(IReadOnlyList<Work> work, IReadOnlyList<SalaryCalculator.Excuse> excuses)
        => new(December, Today, new(2026, 1, 1), true, [Monthly], Calendar, work, excuses);

    /// <summary>A full 9 to 5 on every working day of December but these.</summary>
    private static List<Work> FullDaysBut(params DateOnly[] days)
        => HoursLedger.Days(December, December.AddMonths(1))
            .Where(d => Calendar.HoursOn(d) is not null && !days.Contains(d))
            .Select((d, i) => new Work(i + 1, d, 540, 480))
            .ToList();
}
