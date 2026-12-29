using ID_Indetails.api.Business.Pay;
using ID_Indetails.api.Business.Payroll;
using ID_Indetails.api.Business.Projects;
using ID_Indetails.api.Business.WorkingTime;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Finance;

/// <summary>
/// A project's cost, profit and margin, in USD. Every cost is converted at the company exchange rate
/// in force on the day it happened; a cost with no rate that day is left out and reported as unconverted.
/// <list type="bullet">
/// <item>Cost = employee labour (hours × the hourly cost in force that day, the hours paid as overtime at the overtime
/// rate × the multiplier instead, plus everyone's paid breaks) + expenses + site expenses + ground labour.</item>
/// <item>Profit = revenue − cost. Internal projects have no revenue.</item>
/// <item>Margin = profit ÷ revenue, only once it means something: the project is done, at least 5% along,
/// or has at least 10 hours logged.</item>
/// <item>Projected cost = cost ÷ progress, while an open client project is at least 5% along.</item>
/// <item>Revenue recognised to date = revenue × progress, or all of it once done.</item>
/// <item>Cash by week = payments received and cost, added up week by week.</item>
/// </list>
/// </summary>
public static class ProjectFinance
{
    public const int MinProgressForMargin = 5;
    public const int MinHoursForMargin = 10;

    public sealed record CostItem(CostSource Source, string Currency, decimal Amount, DateOnly Day);

    public sealed record UnconvertedCost(CostSource Source, string Currency, decimal Amount);

    public sealed record Costs(
        decimal Labour,
        decimal Expenses,
        decimal SiteExpenses,
        decimal GroundLabour,
        IReadOnlyList<UnconvertedCost> Unconverted)
    {
        public decimal Total => Labour + Expenses + SiteExpenses + GroundLabour;
    }

    /// <param name="OvertimeMinutes">The part paid as overtime, as Salaries pays it: not what made up a short month.</param>
    /// <param name="OvertimeMultiplier">The company's overtime multiplier that day.</param>
    public sealed record WorkedTime(long UserId, DateOnly Day, int Minutes, int OvertimeMinutes, decimal OvertimeMultiplier);

    /// <param name="OvertimeRate">What an hour of overtime costs before the multiplier: the pay's own.</param>
    public sealed record PayRate(long UserId, DateOnly EffectiveFrom, decimal HourlyCost, string Currency, decimal OvertimeRate);

    /// <summary>A row of someone's pay history: a monthly salary.</summary>
    public sealed record PayRecord(long UserId, DateOnly EffectiveFrom, decimal Amount, string Currency, decimal OvertimeRate);

    /// <param name="PocketNet">Execution: what pocket money paid to the project less what was moved from it into the pocket.</param>
    public sealed record Facts(bool IsClientWork, bool IsDone, int ProgressPct, decimal Revenue, int LabourMinutes, decimal PocketNet = 0);

    public sealed record Projection(decimal Cost, decimal Profit, decimal? Margin);

    /// <summary>Where cash stood at the end of a week (Monday to Sunday), in USD, with what that week added.</summary>
    /// <param name="Received">Payments received up to the end of the week.</param>
    /// <param name="Spent">Every cost up to the end of the week.</param>
    /// <param name="GroundLabour">Ground labour up to the end of the week.</param>
    /// <param name="Received">Received up to the end of the week; <paramref name="Spent"/> and <paramref name="GroundLabour"/> likewise.</param>
    /// <param name="SpentInWeek">Every cost dated in the week; <paramref name="LabourInWeek"/> is the employee labour part of it.</param>
    /// <param name="MinutesInWeek">Hours logged in the week, priced or not.</param>
    public sealed record CashWeek(
        DateOnly WeekStart,
        decimal Received,
        decimal Spent,
        decimal GroundLabour,
        decimal ReceivedInWeek,
        decimal GroundLabourInWeek,
        decimal SpentInWeek,
        decimal LabourInWeek,
        int MinutesInWeek)
    {
        public decimal Profit => Received - Spent;
    }

    public sealed record Summary(
        decimal Revenue,
        decimal RecognisedToDate,
        decimal Cost,
        decimal Profit,
        decimal? Margin,
        bool MarginKnown,
        Projection? Projected,
        decimal CostPerHour);

    /// <summary>
    /// Prices worked time at each person's hourly cost in force that day (their earliest rate for time before it; see
    /// <see cref="RatesOf"/>), and the part paid as overtime at their overtime rate × the multiplier. Time of someone with
    /// no pay record can't be priced and is counted separately.
    /// </summary>
    public static (IReadOnlyList<CostItem> Items, int UnpricedMinutes) PriceLabour(
        IEnumerable<WorkedTime> worked,
        IEnumerable<PayRate> rates)
    {
        var byUser = rates.GroupBy(r => r.UserId).ToDictionary(g => g.Key, g => g.OrderBy(r => r.EffectiveFrom).ToList());
        var items = new List<CostItem>();
        var unpriced = 0;

        foreach (var w in worked)
        {
            if (!byUser.TryGetValue(w.UserId, out var history))
            {
                unpriced += w.Minutes;
                continue;
            }

            var rate = RateOn(history, w.Day);
            var cost = (w.Minutes - w.OvertimeMinutes) / 60m * rate.HourlyCost + w.OvertimeMinutes / 60m * rate.OvertimeRate * w.OvertimeMultiplier;
            items.Add(new CostItem(CostSource.Labour, rate.Currency, cost, w.Day));
        }

        return (items, unpriced);
    }

    /// <summary>A cost with no exchange rate on its day, in its own currency.</summary>
    public sealed record DatedUnconverted(CostSource Source, string Currency, decimal Amount, DateOnly Day);

    /// <summary>Each cost on its day in USD; costs with no exchange rate that day are left out here and listed by <see cref="Unconvertible"/>.</summary>
    public static IReadOnlyList<Recognition.DatedCost> DatedUsd(IEnumerable<CostItem> items, ExchangeRateTable rates)
        => items
            .Select(i => (i.Source, i.Day, Usd: rates.ToUsd(i.Amount, i.Currency, i.Day)))
            .Where(i => i.Usd is not null)
            .Select(i => new Recognition.DatedCost(i.Source, i.Day, i.Usd!.Value))
            .ToList();

    /// <summary>The costs <see cref="DatedUsd"/> leaves out: those with no exchange rate on their day.</summary>
    public static IReadOnlyList<DatedUnconverted> Unconvertible(IEnumerable<CostItem> items, ExchangeRateTable rates)
        => items
            .Where(i => rates.ToUsd(i.Amount, i.Currency, i.Day) is null)
            .Select(i => new DatedUnconverted(i.Source, i.Currency.ToUpperInvariant(), i.Amount, i.Day))
            .ToList();

    /// <summary>
    /// One person's pay history as hourly costs over time: each salary at its rate in each month
    /// (<see cref="PayRules.HourlyRate"/>), one rate a month up to <paramref name="until"/>, each with the pay's overtime
    /// rate. Ordered by date.
    /// Months paid as a fixed salary (<see cref="RoleHistory.FixedSalaryMonth"/>) cost nothing: that salary is a company
    /// cost, counted once on the company overview, and pricing their hours would also give it away. A role change or a move
    /// to the other business only touches the months it falls in and after, so it never changes what earlier months cost.
    /// </summary>
    public static IReadOnlyList<PayRate> RatesOf(IEnumerable<PayRecord> history, PersonCalendar calendar, DateOnly until, RoleHistory roles)
    {
        var ordered = history.OrderBy(p => p.EffectiveFrom).ToList();
        var rates = new List<PayRate>();

        for (var i = 0; i < ordered.Count; i++)
        {
            var pay = ordered[i];
            var end = i + 1 < ordered.Count ? ordered[i + 1].EffectiveFrom : until.AddDays(1);
            var from = pay.EffectiveFrom;
            do
            {
                rates.Add(new PayRate(pay.UserId, from, PayRules.HourlyRate(pay.Amount, from, calendar), pay.Currency, pay.OvertimeRate));
                from = new DateOnly(from.Year, from.Month, 1).AddMonths(1);
            }
            while (from < end);
        }

        return ByRole(rates, roles);
    }

    /// <summary>The rates (overtime too) at 0 in fixed-salary months, with a new rate where the month of a role change or a move starts and ends.</summary>
    private static IReadOnlyList<PayRate> ByRole(IReadOnlyList<PayRate> rates, RoleHistory roles)
    {
        if (rates.Count == 0)
        {
            return rates;
        }

        var changeMonths = roles.Changes.Concat(roles.Moves).Select(c => new DateOnly(c.Day.Year, c.Day.Month, 1)).Order().ToList();
        var days = rates.Select(r => r.EffectiveFrom).Concat(changeMonths).Concat(changeMonths.Select(m => m.AddMonths(1))).ToList();
        // time before the first rate is priced at it, so when a change comes first, the months before it get a rate of
        // their own
        if (changeMonths.Count > 0 && changeMonths[0] <= rates[0].EffectiveFrom)
        {
            days.Add(changeMonths[0].AddDays(-1));
        }

        return days.Distinct().Order().Select(day =>
        {
            var rate = RateOn(rates, day);
            return roles.FixedSalaryMonth(day)
                ? rate with { EffectiveFrom = day, HourlyCost = 0, OvertimeRate = 0 }
                : rate with { EffectiveFrom = day };
        }).ToList();
    }

    /// <summary>The rate in force on the day, from a person's history ordered by date; their earliest rate for days before it.</summary>
    public static PayRate RateOn(IReadOnlyList<PayRate> history, DateOnly day)
        => history.LastOrDefault(r => r.EffectiveFrom <= day) ?? history[0];

    /// <summary>
    /// A person's hourly cost over a month: each working day's rate weighted by its paid hours, so a month with a pay
    /// change shows the rate its days were paid at together (the month's blended rate, as Salaries has it). Null for a
    /// month with no working days on their calendar.
    /// </summary>
    public static PayRate? MonthRate(IReadOnlyList<PayRate> history, DateOnly month, PersonCalendar calendar)
    {
        var start = new DateOnly(month.Year, month.Month, 1);
        var days = HoursLedger.Days(start, start.AddMonths(1))
            .Select(d => (Day: d, Minutes: calendar.HoursOn(d)?.Span ?? 0))
            .Where(d => d.Minutes > 0)
            .ToList();
        if (days.Count == 0)
        {
            return null;
        }

        var cost = days.Sum(d => RateOn(history, d.Day).HourlyCost * d.Minutes) / days.Sum(d => d.Minutes);
        return RateOn(history, days[0].Day) with { EffectiveFrom = start, HourlyCost = Math.Round(cost, 4, MidpointRounding.AwayFromZero) };
    }

    public static Costs ToUsd(IEnumerable<CostItem> items, ExchangeRateTable rates)
    {
        var usd = new Dictionary<CostSource, decimal>();
        var unconverted = new Dictionary<(CostSource, string), decimal>();

        foreach (var item in items)
        {
            if (rates.ToUsd(item.Amount, item.Currency, item.Day) is { } amount)
            {
                usd[item.Source] = usd.GetValueOrDefault(item.Source) + amount;
            }
            else
            {
                var key = (item.Source, item.Currency.ToUpperInvariant());
                unconverted[key] = unconverted.GetValueOrDefault(key) + item.Amount;
            }
        }

        return new Costs(
            Round(usd.GetValueOrDefault(CostSource.Labour)),
            Round(usd.GetValueOrDefault(CostSource.Expenses)),
            Round(usd.GetValueOrDefault(CostSource.SiteExpense)),
            Round(usd.GetValueOrDefault(CostSource.GroundLabour)),
            unconverted.Select(u => new UnconvertedCost(u.Key.Item1, u.Key.Item2, Round(u.Value))).ToList());
    }

    /// <summary>
    /// The running cash position week by week, from the week of <paramref name="from"/> to the week of
    /// <paramref name="to"/>, weeks starting on <paramref name="weekStart"/> (Monday for Execution's labour weeks).
    /// Anything dated before the first week counts in its running totals. Costs are converted as in
    /// <see cref="ToUsd"/>, and one with no rate that day is left out.
    /// </summary>
    /// <param name="work">Minutes logged, by day.</param>
    public static IReadOnlyList<CashWeek> CashByWeek(
        IEnumerable<CostItem> items,
        IEnumerable<(DateOnly Day, decimal Usd)> payments,
        IEnumerable<(DateOnly Day, int Minutes)> work,
        ExchangeRateTable rates,
        DateOnly from,
        DateOnly to,
        DayOfWeek weekStart = DayOfWeek.Monday)
    {
        var costs = items
            .Select(i => (i.Day, i.Source, Usd: rates.ToUsd(i.Amount, i.Currency, i.Day)))
            .Where(c => c.Usd is not null)
            .ToList();
        var paid = payments.ToList();
        var logged = work.ToList();
        var weeks = new List<CashWeek>();

        for (var week = WeekOf(from, weekStart); week <= WeekOf(to, weekStart); week = week.AddDays(7))
        {
            var end = week.AddDays(7);
            bool InWeek(DateOnly day) => day >= week && day < end;
            weeks.Add(new CashWeek(
                week,
                Round(paid.Where(p => p.Day < end).Sum(p => p.Usd)),
                Round(costs.Where(c => c.Day < end).Sum(c => c.Usd!.Value)),
                Round(costs.Where(c => c.Day < end && c.Source == CostSource.GroundLabour).Sum(c => c.Usd!.Value)),
                Round(paid.Where(p => InWeek(p.Day)).Sum(p => p.Usd)),
                Round(costs.Where(c => InWeek(c.Day) && c.Source == CostSource.GroundLabour).Sum(c => c.Usd!.Value)),
                Round(costs.Where(c => InWeek(c.Day)).Sum(c => c.Usd!.Value)),
                Round(costs.Where(c => InWeek(c.Day) && c.Source == CostSource.Labour).Sum(c => c.Usd!.Value)),
                logged.Where(w => InWeek(w.Day)).Sum(w => w.Minutes)));
        }

        return weeks;
    }

    public static Summary Summarise(Facts facts, Costs costs)
    {
        var revenue = facts.IsClientWork ? facts.Revenue : 0;
        var cost = costs.Total;
        var profit = revenue - cost + facts.PocketNet;
        var hours = facts.LabourMinutes / 60m;
        var marginKnown = facts.IsDone || facts.ProgressPct >= MinProgressForMargin || hours >= MinHoursForMargin;

        Projection? projected = null;
        if (!facts.IsDone && facts.IsClientWork && facts.ProgressPct >= MinProgressForMargin)
        {
            var projectedCost = Round(cost / (facts.ProgressPct / 100m));
            var projectedProfit = revenue - projectedCost + facts.PocketNet;
            projected = new Projection(projectedCost, projectedProfit, MarginOf(projectedProfit, revenue));
        }

        var progress = facts.IsDone ? 1m : Math.Clamp(facts.ProgressPct, 0, 100) / 100m;

        return new Summary(
            revenue,
            Round(revenue * progress),
            cost,
            profit,
            marginKnown ? MarginOf(profit, revenue) : null,
            marginKnown,
            projected,
            hours > 0 ? Round(cost / hours) : 0);
    }

    /// <summary>The one margin rule, for projects and periods alike: profit ÷ revenue to 4 decimal places, while there is revenue.</summary>
    public static decimal? MarginOf(decimal profit, decimal revenue)
        => revenue > 0 ? Math.Round(profit / revenue, 4, MidpointRounding.AwayFromZero) : null;

    private static DateOnly WeekOf(DateOnly day, DayOfWeek weekStart) => day.AddDays(-(((int)day.DayOfWeek - (int)weekStart + 7) % 7));

    private static decimal Round(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);
}
