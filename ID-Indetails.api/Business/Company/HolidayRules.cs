using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Business.Payroll;
using ID_Indetails.api.Business.TimeOff;
using ID_Indetails.api.Business.WorkingTime;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Company;

/// <summary>
/// Company holidays (decided 2 December 2026). Each day of a holiday is a paid day off for every Design employee whose
/// schedule has it as a working day:
/// <list type="bullet">
/// <item>it reaches pay as a paid day excuse (<see cref="ExcuseIn"/>): nothing is expected, the hourly rate doesn't change,
/// the day counts toward the overtime threshold and its pay is the company's (paid leave), never a project's;</item>
/// <item>it wins over time off and hand excuses: their days drop the holiday (<see cref="WithoutHolidays"/>), so a day
/// counts once and unpaid time off never deducts a holiday;</item>
/// <item>hours put on it wait for a super admin's approval, as on a day of time off (<see cref="PeriodsOn"/>), and hours
/// already there when it is added become overtime.</item>
/// </list>
/// A day can start at an hour instead (decided 10 December 2026): before it, a normal working day; from it, the part of
/// each person's schedule left is paid holiday hours (<see cref="PersonCalendar.HolidayMinutesOn"/>), never
/// short, and hours logged from then on wait for approval. Time off and hand excuses that day cover only the part before.
/// Admins, super admins and Execution's site staff are on a fixed salary, so a holiday changes nothing for them.
/// </summary>
public static class HolidayRules
{
    public const int MaxNameLength = 100;

    public const int MaxDays = 31;

    /// <summary>
    /// The earliest day a holiday can cover: the first month with an overtime threshold, so marking hours already logged
    /// as overtime never adds cost to a project (projects price every hour of such a month at the hourly rate).
    /// </summary>
    public static readonly DateOnly FirstDay = new(2026, 11, 1);

    /// <summary>How many days before a holiday everyone is reminded of it (decided 24 December 2026).</summary>
    public static readonly IReadOnlyList<int> ReminderDays = [5, 1];

    /// <summary>The holiday days following each other from <paramref name="first"/>; none unless a stretch starts that day.</summary>
    public static IReadOnlyList<DateOnly> StretchFrom(DateOnly first, IReadOnlySet<DateOnly> days)
    {
        var stretch = new List<DateOnly>();
        if (days.Contains(first.AddDays(-1)))
        {
            return stretch;
        }

        for (var day = first; days.Contains(day); day = day.AddDays(1))
        {
            stretch.Add(day);
        }

        return stretch;
    }

    /// <param name="takenByOthers">The days among these that another holiday already covers.</param>
    public static RuleDenial? Check(IReadOnlyCollection<DateOnly> days, IReadOnlyCollection<DateOnly> takenByOthers)
    {
        if (days.Any(d => d < FirstDay))
        {
            return RuleDenial.Invalid(ErrorCodes.HolidayTooEarly, "days", $"Holidays start from {FirstDay:d MMMM yyyy}.");
        }

        return takenByOthers.Count > 0
            ? RuleDenial.BusinessRule(ErrorCodes.HolidayDayTaken, $"Another holiday already covers {DayList(takenByOthers)}.")
            : null;
    }

    /// <summary>The holiday days of the month as one paid day excuse; none when the month has none.</summary>
    public static SalaryCalculator.Excuse? ExcuseIn(DateOnly month, IReadOnlySet<DateOnly> holidays)
    {
        var next = month.AddMonths(1);
        var days = holidays.Where(d => d >= month && d < next).Order().ToList();
        return days.Count == 0 ? null : new SalaryCalculator.Excuse(ExcuseKind.Days, null, days, IsPaid: true, Holiday: true);
    }

    /// <summary>A day excuse or time off without the holiday days: the holiday stands in for them.</summary>
    public static SalaryCalculator.Excuse WithoutHolidays(SalaryCalculator.Excuse excuse, IReadOnlySet<DateOnly> holidays)
        => excuse.Days.Any(holidays.Contains) ? excuse with { Days = excuse.Days.Where(d => !holidays.Contains(d)).ToList() } : excuse;

    /// <summary>
    /// The holiday days among <paramref name="days"/> that are working days for the person, as time-off periods, so hours
    /// put on them wait for approval exactly as on a day of time off.
    /// </summary>
    public static IReadOnlyList<TimeOffRules.Period> PeriodsOn(IEnumerable<DateOnly> days, IReadOnlySet<DateOnly> holidays, Func<DateOnly, bool> isWorkingDay)
        => days.Distinct()
            .Where(d => holidays.Contains(d) && isWorkingDay(d))
            .Select(d => new TimeOffRules.Period(0, d, d, TimeOffStatus.Approved, null, IsPaid: true))
            .ToList();

    /// <summary>
    /// Whether work from <paramref name="localStart"/> to <paramref name="localEnd"/> (company time) is on a holiday day's
    /// holiday: any of it on a whole-day holiday; on one that starts at an hour, the part of the day from then on.
    /// </summary>
    public static bool Reaches(DateOnly day, int? startMinute, DateTime localStart, DateTime localEnd)
    {
        var dayStart = day.ToDateTime(TimeOnly.MinValue);
        var from = startMinute is { } minute ? dayStart.AddMinutes(minute) : dayStart;
        return localStart < dayStart.AddDays(1) && localEnd > from;
    }

    /// <summary>Whether a day the holiday starts on at an hour leaves the person any holiday: their hours run past it.</summary>
    public static bool LeavesHoliday(WorkHours? hours, int startMinute) => hours is not null && hours.End > startMinute;

    /// <summary>
    /// Each day that starts at an hour is one of the holiday's days, at a quarter hour after midnight and before the
    /// next one; a day given twice is refused.
    /// </summary>
    public static RuleDenial? CheckStarts(IReadOnlyCollection<DateOnly> days, IReadOnlyList<(DateOnly Day, int Minute)> starts)
    {
        if (starts.Any(s => !days.Contains(s.Day)))
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "starts", "A start time is for one of the holiday's days.");
        }

        if (starts.Select(s => s.Day).Distinct().Count() != starts.Count)
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "starts", "Give each day one start time.");
        }

        return starts.Any(s => s.Minute <= 0 || s.Minute >= 24 * 60 || s.Minute % StartStep != 0)
            ? RuleDenial.Invalid(ErrorCodes.ValidationFailed, "starts", "Choose a start time on the quarter hour, after midnight.")
            : null;
    }

    /// <summary>Start times are on the quarter hour.</summary>
    public const int StartStep = 15;

    /// <summary>Hours logged for someone else can't land on a holiday without that approval.</summary>
    public static RuleDenial HoursLoggedForSomeone(DateOnly day)
        => RuleDenial.BusinessRule(ErrorCodes.TimeOffDay, $"{day:d MMM yyyy} is a holiday: hours logged for someone else can't go on it without approval.");

    /// <summary>A holiday is not excused by hand too: it would count twice.</summary>
    public static RuleDenial? CheckExcuse(IReadOnlyList<DateOnly> days, IReadOnlySet<DateOnly> holidays)
    {
        var clash = days.Where(holidays.Contains).ToList();
        return clash.Count > 0
            ? RuleDenial.BusinessRule(ErrorCodes.ExcuseOnHoliday, $"{DayList(clash)} {(clash.Count == 1 ? "is a holiday" : "are holidays")} already.")
            : null;
    }

    private static string DayList(IEnumerable<DateOnly> days) => string.Join(", ", days.Order().Select(d => d.ToString("d MMM yyyy")));
}
