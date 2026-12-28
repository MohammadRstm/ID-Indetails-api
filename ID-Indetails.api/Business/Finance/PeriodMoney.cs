using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Finance;

/// <summary>
/// A domain's money over a period, live: it moves as soon as a payment is recorded or a cost is added.
/// <list type="bullet">
/// <item>Revenue: the money received in the period, each payment counted on the day it arrived.</item>
/// <item>Cost: every cost dated inside the period, by source. Costs with no exchange rate on their day are listed
/// apart, in their own currency (<see cref="Unconverted"/>).</item>
/// <item>Margin: profit ÷ revenue while there is revenue (<see cref="ProjectFinance.MarginOf"/>).</item>
/// </list>
/// </summary>
public static class PeriodMoney
{
    public sealed record CostTotals(decimal Labour, decimal Expenses, decimal SiteExpenses, decimal GroundLabour)
    {
        public decimal Total => Labour + Expenses + SiteExpenses + GroundLabour;
    }

    /// <summary>Revenue in a period: the payments received in it (in USD), each on the day it arrived.</summary>
    public static decimal Received(IEnumerable<(DateOnly Day, decimal Usd)> payments, DateOnly from, DateOnly to)
        => Round(payments.Where(p => p.Day >= from && p.Day <= to).Sum(p => p.Usd));

    public static CostTotals Costs(IEnumerable<Recognition.DatedCost> costs, DateOnly from, DateOnly to)
    {
        var inside = costs.Where(c => c.Day >= from && c.Day <= to).ToList();
        decimal Of(CostSource source) => inside.Where(c => c.Source == source).Sum(c => c.Usd);
        return new CostTotals(Of(CostSource.Labour), Of(CostSource.Expenses), Of(CostSource.SiteExpense), Of(CostSource.GroundLabour));
    }

    public static IReadOnlyList<ProjectFinance.UnconvertedCost> Unconverted(
        IEnumerable<ProjectFinance.DatedUnconverted> costs,
        DateOnly from,
        DateOnly to)
        => costs
            .Where(c => c.Day >= from && c.Day <= to)
            .GroupBy(c => (c.Source, c.Currency))
            .Select(g => new ProjectFinance.UnconvertedCost(g.Key.Source, g.Key.Currency, Round(g.Sum(c => c.Amount))))
            .OrderBy(u => u.Source)
            .ThenBy(u => u.Currency)
            .ToList();

    /// <summary>
    /// A period's received, cost, period cash profit and margin. The profit is received less the cost total rounded once,
    /// never less parts rounded one by one, so every view of the same days gives the same cent. No pocket money: that is
    /// a site's all-time cash profit, not a period's.
    /// </summary>
    public sealed record Figures(decimal Received, CostTotals Cost, decimal Profit, decimal? Margin);

    public static Figures Of(IEnumerable<(DateOnly Day, decimal Usd)> payments, IEnumerable<Recognition.DatedCost> costs, DateOnly from, DateOnly to)
    {
        var received = Received(payments, from, to);
        var cost = Costs(costs, from, to);
        var profit = received - Round(cost.Total);
        return new Figures(received, cost, profit, ProjectFinance.MarginOf(profit, received));
    }

    /// <summary>
    /// How much of the company's expenses the businesses' combined profit covers: profit ÷ expenses to 4 decimal places
    /// (1 when it covers them all), 0 when they made no profit; null without expenses.
    /// </summary>
    public static decimal? ExpenseCoverage(decimal grossProfit, decimal expenses)
        => expenses > 0 ? Math.Round(Math.Max(grossProfit, 0m) / expenses, 4, MidpointRounding.AwayFromZero) : null;

    public static decimal Round(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);
}
