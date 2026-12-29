namespace ID_Indetails.api.Business.Finance;

/// <summary>The average price of a set of projects and how far prices usually sit from it (the standard deviation).</summary>
public static class ProjectPrices
{
    /// <param name="Average">Null without a price.</param>
    /// <param name="Deviation">The population standard deviation; null with fewer than two prices.</param>
    /// <param name="UsualFrom">The average less the deviation, never below zero.</param>
    /// <param name="UsualTo">The average plus the deviation.</param>
    public sealed record Stats(decimal? Average, decimal? Deviation, decimal? UsualFrom, decimal? UsualTo);

    public static Stats Of(IReadOnlyCollection<decimal> prices)
    {
        if (prices.Count == 0)
        {
            return new Stats(null, null, null, null);
        }

        var average = prices.Average();
        if (prices.Count == 1)
        {
            return new Stats(PeriodMoney.Round(average), null, null, null);
        }

        var deviation = (decimal)Math.Sqrt((double)prices.Average(p => (p - average) * (p - average)));
        return new Stats(
            PeriodMoney.Round(average),
            PeriodMoney.Round(deviation),
            PeriodMoney.Round(Math.Max(0m, average - deviation)),
            PeriodMoney.Round(average + deviation));
    }
}
