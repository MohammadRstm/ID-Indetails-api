using ID_Indetails.api.Business.Company;
using ID_Indetails.api.Business.Payroll;
using ID_Indetails.api.Business.WorkingTime;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;
using Shouldly;
using Work = ID_Indetails.api.Business.Payroll.Overtime.Work;

namespace ID_Indetails.UnitTests.Business;

/// <summary>
/// Holidays that start at an hour (decided 10 December 2026): Thursday 24 December 2026 is a holiday from 1 PM. A 9 to 5
/// with a paid hour of break, Monday to Friday; December 2026 has 23 working days (184 hours).
/// </summary>
public class HolidayStartTests
{
    private const byte MondayToFriday = 62;
    private const int OnePm = 780;
    private static readonly DateOnly December = new(2026, 12, 1);
    private static readonly DateOnly Today = new(2027, 1, 10);
    private static readonly DateOnly Eve = new(2026, 12, 24);

    private static readonly PersonCalendar.Policy Week = new(new(2026, 11, 1), MondayToFriday, 540, 1020, 60, 1.5m, 184);
    private static readonly Dictionary<DateOnly, string> Names = new() { [Eve] = "Christmas Eve" };
    private static readonly Dictionary<DateOnly, int> Starts = new() { [Eve] = OnePm };
    private static readonly PersonCalendar Calendar = new([Week], [], Names, Starts);

    // 1,840 a month: 10 an hour over 184 hours
    private static readonly SalaryCalculator.PayTerms Monthly = new(new(2026, 1, 1), 1840m, "USD", 10m);

    private static PersonCalendar Own(int start, int end)
        => new([Week], [new PersonCalendar.Schedule(new(2026, 11, 1), false,
            Enumerable.Range(1, 5).ToDictionary(d => d, _ => (start, end)))], Names, Starts);

    [Fact]
    public void The_day_works_until_the_holiday_starts_and_the_rest_of_each_person_s_day_is_paid_holiday()
    {
        Calendar.WorkingHoursOn(Eve).ShouldBe(new WorkHours(540, OnePm, 60, true));
        Calendar.HolidayMinutesOn(Eve).ShouldBe(240);
        Calendar.HolidayExpectedOn(Eve).ShouldBe(240);
        Calendar.HoursOn(Eve)!.End.ShouldBe(1020);
        Calendar.Holidays.ShouldNotContain(Eve);

        // 8 to 2: one hour off; 7 to 12: none; 2 to 6: the whole day
        Own(480, 840).WorkingHoursOn(Eve)!.End.ShouldBe(OnePm);
        Own(480, 840).HolidayMinutesOn(Eve).ShouldBe(60);
        Own(420, 720).WorkingHoursOn(Eve)!.End.ShouldBe(720);
        Own(420, 720).HolidayMinutesOn(Eve).ShouldBe(0);
        Own(840, 1080).WorkingHoursOn(Eve).ShouldBeNull();
        Own(840, 1080).HolidayMinutesOn(Eve).ShouldBe(240);
    }

    [Fact]
    public void Its_holiday_hours_are_never_short_count_toward_the_threshold_and_are_paid_leave()
    {
        var work = FullDaysBut(Eve).Append(new Work(900, Eve, 540, 240)).ToList();
        var input = Input(work, []);
        var pay = SalaryCalculator.Calculate(input)!;

        pay.Ledger!.Short.ShouldBe(0);
        pay.Ledger.Expected.ShouldBe(22 * 480 + 240);
        pay.Total.ShouldBe(1840m);
        pay.CountedMinutes.ShouldBe(184 * 60);
        SalaryCalculator.PaidLeavePay(input, pay).ShouldBe(40m);
    }

    [Fact]
    public void Unpaid_time_off_that_day_deducts_only_the_hours_before_the_holiday()
    {
        var timeOff = new SalaryCalculator.Excuse(ExcuseKind.Days, null, [Eve], IsPaid: false, TimeOff: true);
        var pay = SalaryCalculator.Calculate(Input(FullDaysBut(Eve), [timeOff]))!;

        // 9 to 1 unpaid, 4h at 10 an hour; from 1 PM the holiday pays
        pay.Deduction.ShouldBe(40m);
        pay.Total.ShouldBe(1800m);
        pay.Ledger!.Short.ShouldBe(0);
    }

    [Fact]
    public void Hours_approved_as_overtime_are_overtime_only_from_the_hour_the_holiday_starts()
    {
        var splits = Overtime.Of([new Work(1, Eve, 540, 480, AllOvertime: true), new Work(2, Eve, 840, 120, AllOvertime: true)], Calendar);

        splits.Single(s => s.Id == 1).Overtime.ShouldBe(240);
        splits.Single(s => s.Id == 2).Overtime.ShouldBe(120);
    }

    [Fact]
    public void Work_is_on_the_holiday_only_once_it_reaches_the_start()
    {
        var eve = Eve.ToDateTime(TimeOnly.MinValue);

        HolidayRules.Reaches(Eve, OnePm, eve.AddHours(9), eve.AddHours(13)).ShouldBeFalse();
        HolidayRules.Reaches(Eve, OnePm, eve.AddHours(12), eve.AddHours(14)).ShouldBeTrue();
        HolidayRules.Reaches(Eve, null, eve.AddHours(9), eve.AddHours(10)).ShouldBeTrue();
        HolidayRules.LeavesHoliday(new WorkHours(420, 720, 60), OnePm).ShouldBeFalse();
        HolidayRules.LeavesHoliday(new WorkHours(480, 840, 60), OnePm).ShouldBeTrue();
    }

    [Fact]
    public void A_start_is_on_the_quarter_hour_for_one_of_the_holiday_s_days()
    {
        HolidayRules.CheckStarts([Eve], [(Eve, OnePm)]).ShouldBeNull();
        HolidayRules.CheckStarts([Eve], [(Eve, 790)])!.Code.ShouldBe(ErrorCodes.ValidationFailed);
        HolidayRules.CheckStarts([Eve], [(Eve, 0)]).ShouldNotBeNull();
        HolidayRules.CheckStarts([Eve], [(new DateOnly(2026, 12, 23), OnePm)]).ShouldNotBeNull();
        HolidayRules.CheckStarts([Eve], [(Eve, OnePm), (Eve, 840)]).ShouldNotBeNull();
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
