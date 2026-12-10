using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Business.Finance;
using ID_Indetails.api.Constants;

namespace ID_Indetails.api.Business.Reports;

/// <summary>One month of the company's cash, in USD.</summary>
/// <param name="DesignPayments">What Design's clients paid (with TVA: it is cash in hand).</param>
/// <param name="Supervision">Supervision taken from Execution sites' accounts.</param>
/// <param name="AdvancesRepaid">Advances paid back in cash (those taken off a salary lower <paramref name="Salaries"/> instead).</param>
/// <param name="PutIn">Money put in by hand (<see cref="Models.CompanyCashAdjustment"/>).</param>
/// <param name="Salaries">What was handed over: salaries less what came off them for advances.</param>
/// <param name="Office">The month's overhead lines.</param>
/// <param name="OneOffs">One-off company expenses.</param>
/// <param name="Advances">Salary advances given.</param>
/// <param name="ProjectCosts">Design's project expenses.</param>
/// <param name="TakenOut">Money taken out by hand.</param>
public sealed record CashMonth(
    DateOnly Month,
    decimal DesignPayments,
    decimal Supervision,
    decimal AdvancesRepaid,
    decimal PutIn,
    decimal Salaries,
    decimal Office,
    decimal OneOffs,
    decimal Advances,
    decimal ProjectCosts,
    decimal TakenOut)
{
    public decimal In => DesignPayments + Supervision + AdvancesRepaid + PutIn;

    public decimal Out => Salaries + Office + OneOffs + Advances + ProjectCosts + TakenOut;

    public decimal Net => In - Out;
}

/// <summary>Where money went over the year: a category of overhead or one-off expenses, or one of the cash book's own lines.</summary>
public sealed record CashCategory(string Name, decimal Amount);

/// <summary>Money put in or taken out by hand, with its reason.</summary>
public sealed record CashAdjustmentLine(long Id, DateOnly Day, decimal Amount, string Reason, string By);

/// <summary>
/// The company's cash over a year: what it started with, every month's money in and out, and the year's adjustments.
/// Execution sites' own money (their clients' payments, site expenses, ground labour, pocket money) stays in their
/// accounts; only the supervision taken from them reaches the company.
/// </summary>
/// <param name="OpeningSet">Whether the opening was set by hand; otherwise it is last year's closing balance.</param>
/// <param name="Unconverted">Amounts in a currency with no rate for their day, left out of the figures.</param>
public sealed record CashBook(
    int Year,
    decimal Opening,
    bool OpeningSet,
    string? OpeningReason,
    IReadOnlyList<CashMonth> Months,
    IReadOnlyList<CashCategory> Categories,
    IReadOnlyList<CashAdjustmentLine> Adjustments,
    IReadOnlyList<(string Currency, decimal Total)> Unconverted)
{
    public decimal In => Months.Sum(m => m.In);

    public decimal Out => Months.Sum(m => m.Out);

    public decimal Closing => Opening + Months.Sum(m => m.Net);

    /// <summary>The balance at the end of each month, in order.</summary>
    public IReadOnlyList<decimal> Balances => CompanyCashRules.Balances(Opening, Months);
}

/// <summary>
/// The company's cash book (owner decisions, 10 Dec 2026): it starts in 2027. A year's opening is the previous year's
/// closing balance unless one is set by hand, with a reason; money put in or taken out during the year is an
/// adjustment, with a reason. Only whole months count: the year in progress runs to the end of last month.
/// </summary>
public static class CompanyCashRules
{
    public const int FirstYear = 2027;

    public const int ReasonMaxLength = 300;

    /// <summary>The last day counted: all of a past year; the end of last month in this one; null before any month has ended.</summary>
    public static DateOnly? Through(int year, DateOnly today)
    {
        if (year < today.Year)
        {
            return new DateOnly(year, 12, 31);
        }

        return year == today.Year && today.Month > 1 ? new DateOnly(year, today.Month, 1).AddDays(-1) : null;
    }

    /// <summary>What a year starts with: the one set by hand, else last year's closing; null when neither exists.</summary>
    public static decimal? Opening(decimal? set, decimal? lastClosing) => set ?? lastClosing;

    public static IReadOnlyList<decimal> Balances(decimal opening, IReadOnlyList<CashMonth> months)
    {
        var balance = opening;
        return months.Select(m => balance += m.Net).ToList();
    }

    /// <summary>A year whose opening may be set: from the first year to next year (set at the turn of the year).</summary>
    public static RuleDenial? CheckYear(int year, DateOnly today)
        => year < FirstYear || year > today.Year + 1
            ? RuleDenial.Invalid(ErrorCodes.ValidationFailed, "year", $"The cash book runs from {FirstYear}; choose a year from then to next year.")
            : null;

    public static RuleDenial? CheckReason(string? reason)
        => string.IsNullOrWhiteSpace(reason)
            ? RuleDenial.Invalid(ErrorCodes.ValidationFailed, "reason", "Say why.")
            : reason.Trim().Length > ReasonMaxLength
                ? RuleDenial.Invalid(ErrorCodes.ValidationFailed, "reason", $"Keep the reason to {ReasonMaxLength} characters.")
                : null;

    /// <summary>An adjustment's amount and day: not zero, in a year the cash book keeps, never in the future (its reason is <see cref="CheckReason"/>).</summary>
    public static RuleDenial? CheckAdjustment(decimal amount, DateOnly day, DateOnly today)
    {
        if (amount == 0)
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "amount", "Enter the amount put in or taken out.");
        }

        if (day.Year < FirstYear || day > today)
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "day", $"Choose a day from 1 January {FirstYear} to today.");
        }

        return null;
    }

    /// <summary>The year's costs by where they went, biggest first; lines of 0 are left out.</summary>
    public static IReadOnlyList<CashCategory> Categories(
        IReadOnlyList<CashMonth> months,
        IEnumerable<(string Group, decimal Usd)> office,
        IEnumerable<(string Group, decimal Usd)> oneOffs)
    {
        var lines = new List<CashCategory>
        {
            new("Salaries", months.Sum(m => m.Salaries)),
            new("Salary advances", months.Sum(m => m.Advances)),
            new("Design project costs", months.Sum(m => m.ProjectCosts)),
            new("Money taken out", months.Sum(m => m.TakenOut)),
        };
        lines.AddRange(office.Concat(oneOffs)
            .GroupBy(x => x.Group)
            .Select(g => new CashCategory(g.Key, g.Sum(x => x.Usd))));

        return lines
            .Select(l => l with { Amount = PeriodMoney.Round(l.Amount) })
            .Where(l => l.Amount != 0)
            .OrderByDescending(l => l.Amount)
            .ToList();
    }

    /// <summary>A few plain sentences on the year's cash, for the report.</summary>
    public static IReadOnlyList<string> Insights(CashBook book)
    {
        var lines = new List<string>();
        if (book.Months.Count == 0)
        {
            return lines;
        }

        var balances = book.Balances;
        var change = book.Closing - book.Opening;
        lines.Add(change >= 0
            ? $"Cash grew by {Usd(change)} over {Span(book)}."
            : $"Cash fell by {Usd(-change)} over {Span(book)}.");

        var lowest = balances.Select((b, i) => (Balance: b, Month: book.Months[i].Month)).MinBy(x => x.Balance);
        if (lowest.Balance < 0)
        {
            lines.Add($"The balance was below zero at its lowest: {Usd(lowest.Balance)} at the end of {MonthName(lowest.Month)}.");
        }

        if (book.Out > 0 && book.Categories.Count > 0)
        {
            var top = book.Categories[0];
            lines.Add($"{top.Name} took the most: {Usd(top.Amount)}, {Math.Round(top.Amount / book.Out * 100)}% of all the money out.");
        }

        var losing = book.Months.Count(m => m.Net < 0);
        if (losing > 0)
        {
            lines.Add($"{losing} of {book.Months.Count} months paid out more than came in.");
        }

        return lines;
    }

    private static string Span(CashBook book)
        => book.Months.Count == 12 ? book.Year.ToString() : $"{MonthName(book.Months[0].Month)} to {MonthName(book.Months[^1].Month)} {book.Year}";

    private static string MonthName(DateOnly month) => month.ToString("MMMM", System.Globalization.CultureInfo.InvariantCulture);

    private static string Usd(decimal amount)
        => (amount < 0 ? "-$" : "$") + Math.Abs(Math.Round(amount)).ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
}
