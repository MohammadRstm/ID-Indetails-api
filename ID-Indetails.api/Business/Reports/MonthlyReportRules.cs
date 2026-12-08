using System.Globalization;

namespace ID_Indetails.api.Business.Reports;

/// <summary>What the monthly report's words are worked out from: figures already counted elsewhere.</summary>
/// <param name="TrendRevenue">The revenue of the months the report's trend shows (up to 13, ending with this one).</param>
/// <param name="TrendNetProfit">Their net profit, for the average margin.</param>
/// <param name="LeadBusiness">The business that brought in most of the month's revenue; null with none.</param>
/// <param name="Earned">What the month's progress on client projects earned (an estimate, see <see cref="MonthlyReportRules.Earned"/>).</param>
/// <param name="LossMonths">The months of the year so far that closed with a net loss.</param>
/// <param name="OverdueProjects">The projects of the most overdue invoices, most overdue first.</param>
public sealed record MonthlyFacts(
    DateOnly Month,
    decimal Revenue,
    decimal PrevRevenue,
    decimal NetProfit,
    decimal PrevNetProfit,
    decimal TrendRevenue,
    decimal TrendNetProfit,
    string? LeadBusiness,
    decimal LeadShare,
    decimal? LeadMargin,
    decimal? LeadPrevMargin,
    decimal Earned,
    decimal DesignCollected,
    decimal DesignInvoiced,
    decimal Outstanding,
    decimal Overdue,
    int OverdueCount,
    int? OldestOverdueDays,
    IReadOnlyList<string> OverdueProjects,
    decimal NotYetInvoiced,
    int LoggedMinutes,
    int ExpectedMinutes,
    int OvertimeMinutes,
    decimal YearRevenue,
    decimal YearNetProfit,
    IReadOnlyList<DateOnly> LossMonths,
    int LosingProjects,
    decimal Overhead,
    bool HasUnconverted);

/// <summary>
/// The monthly company report's own arithmetic and words (docs/company.md, "Monthly report"). Pure. Every figure
/// comes from the company overview and the businesses' money; the only new one is what progress earned in a month.
/// </summary>
public static class MonthlyReportRules
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>
    /// The furthest a project's progress had come by an instant: the highest percentage set before it, or 0 before any.
    /// Progress that drops (requirements added) and climbs back is counted once, so earnings never go negative.
    /// </summary>
    public static decimal ProgressAt(IReadOnlyList<(DateTime At, decimal Percent)> points, DateTime instant)
    {
        var progress = 0m;
        foreach (var (at, percent) in points)
        {
            if (at >= instant)
            {
                break;
            }

            progress = Math.Max(progress, percent);
        }

        return Math.Clamp(progress, 0, 100);
    }

    /// <summary>
    /// What a project earned over a span: its agreed value times how far its progress moved. An estimate: it takes the
    /// value as it stands now, so a variation order agreed later counts for the earlier months too. With
    /// <see cref="ProgressAt"/>'s furthest progress, it is never negative.
    /// </summary>
    public static decimal Earned(decimal value, decimal progressAtStart, decimal progressAtEnd)
        => Math.Round(value * (progressAtEnd - progressAtStart) / 100m, 2);

    /// <summary>The change from one figure to another as a share of the first; null when the first is zero.</summary>
    public static decimal? Change(decimal now, decimal before)
        => before == 0 ? null : (now - before) / Math.Abs(before);

    /// <summary>The month's findings in a few lines, most important first. Only those the figures support.</summary>
    public static IReadOnlyList<string> Insights(MonthlyFacts f)
    {
        var lines = new List<string>();
        if (f.Revenue != 0 || f.NetProfit != 0)
        {
            var margin = f.Revenue == 0 ? null : (decimal?)(f.NetProfit / f.Revenue);
            var line = $"Net {(f.NetProfit < 0 ? "loss" : "profit")} of {Short(Math.Abs(f.NetProfit))}" + (margin is { } m ? $", a {Pct(m)} net margin" : "");
            if (Change(f.NetProfit, f.PrevNetProfit) is { } c)
            {
                line += $": {(c >= 0 ? "up" : "down")} {Pct(Math.Abs(c))} on the month before ({Short(f.PrevNetProfit)})";
            }

            if (f.TrendRevenue > 0 && margin is { } mm)
            {
                var average = f.TrendNetProfit / f.TrendRevenue;
                line += mm >= average ? $", above the {Pct(average)} average margin of the last months." : $", below the {Pct(average)} average margin of the last months.";
            }
            else
            {
                line += ".";
            }

            lines.Add(line);
        }

        if (f.LeadBusiness is { } lead && f.Revenue > 0)
        {
            var line = $"{lead} brought in {Pct(f.LeadShare, 0)} of the revenue";
            if (f.LeadMargin is { } m)
            {
                line += $", at a {Pct(m)} margin" + (f.LeadPrevMargin is { } p ? $" ({Pct(p)} the month before)" : "");
            }

            lines.Add(line + ".");
        }

        if (f.Earned != 0 || f.Revenue != 0)
        {
            var gap = f.Earned - f.Revenue;
            lines.Add(Math.Abs(gap) <= Math.Max(Math.Abs(f.Revenue), Math.Abs(f.Earned)) * 0.1m
                ? $"Cash and work kept pace: {Short(f.Revenue)} collected against an estimated {Short(f.Earned)} earned by the projects' progress."
                : gap > 0
                    ? $"The projects moved further than clients paid: an estimated {Short(f.Earned)} earned by progress against {Short(f.Revenue)} collected. The {Short(gap)} gap is still to bill or collect."
                    : $"Clients paid ahead of the work: {Short(f.Revenue)} collected against an estimated {Short(f.Earned)} earned by progress.");
        }

        if (f.DesignInvoiced > 0 || f.Overdue > 0)
        {
            var line = $"Design collected {Short(f.DesignCollected)} and invoiced {Short(f.DesignInvoiced)}";
            if (f.Overdue > 0)
            {
                line += $"; {Short(f.Overdue)} is overdue across {f.OverdueCount} invoice{(f.OverdueCount == 1 ? "" : "s")}";
                if (f.Outstanding > 0)
                {
                    line += $" ({Pct(f.Overdue / f.Outstanding, 0)} of what clients owe)";
                }

                if (f.OldestOverdueDays is { } days)
                {
                    line += $", the oldest {days} days";
                }
            }

            lines.Add(line + ".");
        }

        if (f.ExpectedMinutes > 0)
        {
            lines.Add(string.Create(Invariant, $"The Design team logged {Pct((decimal)f.LoggedMinutes / f.ExpectedMinutes)} of its expected hours ({f.LoggedMinutes / 60:N0} h of {f.ExpectedMinutes / 60:N0} h), ")
                + (f.OvertimeMinutes > 0 ? string.Create(Invariant, $"with {f.OvertimeMinutes / 60:N0} h of overtime.") : "with no overtime."));
        }

        if (f.YearRevenue != 0)
        {
            var line = $"Year to date: {Short(f.YearRevenue)} revenue and {Short(f.YearNetProfit)} net profit ({Pct(f.YearNetProfit / f.YearRevenue)}).";
            if (f.LossMonths.Count > 0)
            {
                line += $" {f.LossMonths.Count} month{(f.LossMonths.Count == 1 ? "" : "s")} closed at a loss on a cash basis ({string.Join(", ", f.LossMonths.Select(m => m.ToString("MMM", Invariant)))}).";
            }

            lines.Add(line);
        }

        return lines;
    }

    /// <summary>What to follow up next month, from the same figures.</summary>
    public static IReadOnlyList<string> Watch(MonthlyFacts f)
    {
        var lines = new List<string>();
        if (f.OverdueCount > 0)
        {
            var first = f.OverdueProjects.Take(2).ToList();
            lines.Add($"Chase the {f.OverdueCount} overdue invoice{(f.OverdueCount == 1 ? "" : "s")} ({Short(f.Overdue)})" + (first.Count > 0 ? $", starting with {string.Join(" and ", first)}." : "."));
        }

        if (f.NotYetInvoiced > 0)
        {
            lines.Add($"{Short(f.NotYetInvoiced)} of agreed Design work isn't invoiced yet.");
        }

        if (f.LosingProjects > 0)
        {
            lines.Add($"{f.LosingProjects} project{(f.LosingProjects == 1 ? "" : "s")} cost more this month than {(f.LosingProjects == 1 ? "it" : "they")} brought in: see the projects table.");
        }

        if (f.Overhead == 0)
        {
            lines.Add("No overhead was counted this month: check the company's recurring costs are entered.");
        }

        if (f.HasUnconverted)
        {
            lines.Add("Some amounts have no exchange rate for their day and are left out of these totals.");
        }

        return lines;
    }

    /// <summary>$1.31M, $469k, $8,400.</summary>
    public static string Short(decimal value)
    {
        var a = Math.Abs(value);
        var body = a >= 1_000_000
            ? string.Create(Invariant, $"${a / 1_000_000:0.00}M")
            : a >= 10_000 ? string.Create(Invariant, $"${a / 1_000:0}k") : string.Create(Invariant, $"${a:N0}");
        return (value < 0 ? "-" : "") + body;
    }

    /// <summary>32.4%.</summary>
    public static string Pct(decimal share, int decimals = 1) => (share * 100).ToString("N" + decimals, Invariant) + "%";
}
