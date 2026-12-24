using ID_Indetails.api.Business.Payroll;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.WorkEntries;

/// <summary>
/// What refusing time does to the person's day and month, shown before it is confirmed. The month is worked out as if it
/// had ended with its remaining days worked in full, so what is left to log doesn't hide or inflate the effect.
/// </summary>
public static class RefusalEffect
{
    /// <param name="DayMinutes">What counts that day: the time logged and, where the break counts, the break taken.</param>
    /// <param name="ShortMinutes">The month's short hours; null where no hours are expected of them.</param>
    /// <param name="Pay">The month's pay; null without a salary.</param>
    public sealed record Figures(int DayMinutes, int? ShortMinutes, decimal? Pay, string? Currency);

    /// <param name="kept">What is left of each log being cut, by its id: nothing when it is refused whole.</param>
    public static (Figures Before, Figures After) Of(
        SalaryCalculator.Input month, DateOnly day, IReadOnlyDictionary<long, IReadOnlyList<Overtime.Work>> kept)
    {
        var ended = AsEnded(month, day);
        var after = ended.Work
            .SelectMany(w => kept.TryGetValue(w.Id, out var pieces) ? pieces : [w])
            .Where(w => w.Day >= month.Month && w.Day < month.Month.AddMonths(1))
            .ToList();
        return (FiguresOf(ended, day), FiguresOf(ended with { Work = after }, day));
    }

    private static SalaryCalculator.Input AsEnded(SalaryCalculator.Input month, DateOnly day)
    {
        var next = month.Month.AddMonths(1);
        if (month.Today >= next)
        {
            return month;
        }

        var excused = month.Excuses.SelectMany(e => e.Days).ToHashSet();
        var remaining = HoursLedger.Days(month.Today, next).Where(d => d != day && !excused.Contains(d)).ToList();
        return month with
        {
            Today = next,
            Work = month.Work.Where(w => w.Day < month.Today || w.Day == day).ToList(),
            Excuses = [.. month.Excuses, new SalaryCalculator.Excuse(ExcuseKind.Days, null, remaining, IsPaid: true)],
        };
    }

    private static Figures FiguresOf(SalaryCalculator.Input month, DateOnly day)
    {
        var work = Overtime.Of(month.Work, month.Calendar);
        var onDay = work.Where(w => w.Day == day).ToList();
        var excused = month.Excuses.Any(e => e.Days.Contains(day));
        var breakTaken = month.LedgerApplies && !excused && month.Calendar.ExpectedHoursOn(day) is { BreakCounts: true } hours
            ? hours.BreakTaken(onDay.Sum(w => w.Normal))
            : 0;
        var pay = SalaryCalculator.Calculate(month);
        return new Figures(
            onDay.Sum(w => w.Minutes) + breakTaken,
            month.LedgerApplies ? SalaryCalculator.LedgerOf(month, work).Short : null,
            pay?.Total,
            pay?.Terms.Currency);
    }
}
