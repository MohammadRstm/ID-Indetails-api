using System.Globalization;

namespace ID_Indetails.api.Business.Reports;

/// <summary>One month of the year: what was collected and what was left after every cost.</summary>
public sealed record YearMonth(DateOnly Month, decimal Revenue, decimal NetProfit);

/// <summary>A business over the year, and last year's revenue when there are figures for it.</summary>
public sealed record YearBusiness(string Name, decimal Revenue, decimal Profit, decimal? LastYearRevenue);

/// <summary>What the annual report's words are worked out from: figures already counted elsewhere.</summary>
/// <param name="To">The last day counted: the 31st of December, or today for the year in progress.</param>
/// <param name="LastYearRevenue">The same span of last year's revenue; null when the app has no figures for it.</param>
/// <param name="TopProject">The project that left the most profit over the year, with that profit.</param>
public sealed record AnnualFacts(
    int Year,
    bool InProgress,
    DateOnly To,
    IReadOnlyList<YearMonth> Months,
    decimal Revenue,
    decimal GrossProfit,
    decimal NetProfit,
    decimal? LastYearRevenue,
    decimal? LastYearNetProfit,
    IReadOnlyList<YearBusiness> Businesses,
    decimal Earned,
    (string Title, decimal Profit)? TopProject,
    int LosingProjects,
    int LoggedMinutes,
    int ExpectedMinutes,
    decimal Overdue,
    int OverdueCount,
    decimal NotYetInvoiced);

/// <summary>
/// The annual company report's words (docs/company.md, "Annual report"). Pure. Every figure comes from the company
/// overview and the businesses' money; earned by progress is the monthly report's estimate over the year.
/// </summary>
public static class AnnualReportRules
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>
    /// Whether last year's same months can be compared with this year's: the app has revenue for at least three quarters
    /// of them. A year the company only started using the app in would make every change look enormous.
    /// </summary>
    public static bool Comparable(IReadOnlyList<bool> monthsWithRevenue)
        => monthsWithRevenue.Count > 0 && monthsWithRevenue.Count(m => m) * 4 >= monthsWithRevenue.Count * 3;

    /// <summary>How the year is named: "2026", or "2026 to date" while it is in progress.</summary>
    public static string Name(int year, bool inProgress) => inProgress ? $"{year} to date" : year.ToString(Invariant);

    /// <summary>The year's findings in a few lines, most important first. Only those the figures support.</summary>
    public static IReadOnlyList<string> Insights(AnnualFacts f)
    {
        var lines = new List<string>();
        var span = f.InProgress ? $"In {f.Year} so far (to {f.To.ToString("MMM d", Invariant)})" : $"In {f.Year}";
        var line = $"{span} the company collected {Short(f.Revenue)} and kept {Short(f.NetProfit)} after every cost"
            + (f.Revenue == 0 ? "." : $", a {Pct(f.NetProfit / f.Revenue)} net margin.");
        if (f.LastYearRevenue is { } lastRevenue && lastRevenue != 0)
        {
            var change = (f.Revenue - lastRevenue) / Math.Abs(lastRevenue);
            line += $" Revenue is {(change >= 0 ? "up" : "down")} {Pct(Math.Abs(change))} on the same span of {f.Year - 1}"
                + (f.LastYearNetProfit is { } lastNet ? $", when net profit was {Short(lastNet)}." : ".");
        }
        else
        {
            line += $" The app has too few figures for {f.Year - 1} to compare with.";
        }

        lines.Add(line);

        var counted = f.Months.Where(m => m.Revenue != 0 || m.NetProfit != 0).ToList();
        if (counted.Count > 1)
        {
            var best = counted.MaxBy(m => m.NetProfit)!;
            var worst = counted.MinBy(m => m.NetProfit)!;
            var losses = counted.Count(m => m.NetProfit < 0);
            lines.Add($"The best month was {MonthName(best.Month)} ({Short(best.NetProfit)} net) and the weakest {MonthName(worst.Month)} ({Short(worst.NetProfit)}). "
                + (losses == 0 ? "No month closed at a loss." : $"{losses} of {counted.Count} months closed at a loss on a cash basis, when costs landed before payments."));
        }

        var lead = f.Businesses.Where(b => b.Revenue > 0).MaxBy(b => b.Revenue);
        if (lead is not null && f.Revenue > 0)
        {
            var profitShare = f.GrossProfit == 0 ? null : (decimal?)(lead.Profit / f.GrossProfit);
            var businessLine = $"{lead.Name} brought in {Pct(lead.Revenue / f.Revenue, 0)} of the revenue"
                + (profitShare is { } s ? $" and {Pct(s, 0)} of the gross profit" : "") + ".";
            foreach (var b in f.Businesses.Where(b => b.LastYearRevenue is > 0))
            {
                var change = (b.Revenue - b.LastYearRevenue!.Value) / b.LastYearRevenue.Value;
                businessLine += $" {b.Name} {(change >= 0 ? "grew" : "shrank")} {Pct(Math.Abs(change))} on last year.";
            }

            lines.Add(businessLine);
        }

        if (f.Earned != 0 || f.Revenue != 0)
        {
            var gap = f.Earned - f.Revenue;
            lines.Add(Math.Abs(gap) <= Math.Max(Math.Abs(f.Revenue), Math.Abs(f.Earned)) * 0.1m
                ? $"Over the year, cash and work kept pace: {Short(f.Revenue)} collected against an estimated {Short(f.Earned)} earned by progress."
                : gap > 0
                    ? $"Over the year the projects moved further than clients paid: an estimated {Short(f.Earned)} earned by progress against {Short(f.Revenue)} collected."
                    : $"Over the year clients paid ahead of the work: {Short(f.Revenue)} collected against an estimated {Short(f.Earned)} earned by progress.");
        }

        if (f.TopProject is { } top)
        {
            lines.Add($"The most profitable project was {top.Title}, which left {Short(top.Profit)}."
                + (f.LosingProjects > 0 ? $" {f.LosingProjects} project{(f.LosingProjects == 1 ? "" : "s")} cost more than {(f.LosingProjects == 1 ? "it" : "they")} brought in." : ""));
        }

        if (f.ExpectedMinutes > 0)
        {
            lines.Add(string.Create(Invariant, $"The Design team logged {Pct((decimal)f.LoggedMinutes / f.ExpectedMinutes)} of its expected hours over the year ({f.LoggedMinutes / 60:N0} h of {f.ExpectedMinutes / 60:N0} h)."));
        }

        return lines;
    }

    /// <summary>What to follow up from the year's position.</summary>
    public static IReadOnlyList<string> FollowUps(AnnualFacts f)
    {
        var lines = new List<string>();
        if (f.OverdueCount > 0)
        {
            lines.Add($"{f.OverdueCount} invoice{(f.OverdueCount == 1 ? " is" : "s are")} overdue ({Short(f.Overdue)}).");
        }

        if (f.NotYetInvoiced > 0)
        {
            lines.Add($"{Short(f.NotYetInvoiced)} of agreed Design work isn't invoiced yet.");
        }

        if (f.LosingProjects > 0)
        {
            lines.Add($"Look at the {f.LosingProjects} project{(f.LosingProjects == 1 ? "" : "s")} that lost money over the year: see the projects table.");
        }

        return lines;
    }

    private static string MonthName(DateOnly month) => month.ToString("MMMM", Invariant);

    private static string Short(decimal value) => MonthlyReportRules.Short(value);

    private static string Pct(decimal share, int decimals = 1) => MonthlyReportRules.Pct(share, decimals);
}
