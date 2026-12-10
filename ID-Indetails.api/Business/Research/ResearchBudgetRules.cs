namespace ID_Indetails.api.Business.Research;

/// <summary>
/// The caps on what a research service spends (docs/research.md, "Costs"). Before each paid call, room for its estimate
/// is held; the call goes ahead only if what is spent, what other calls hold and the estimate together stay within every
/// cap it counts against (a search's cap, the service's month). The real cost replaces the hold once the call returns.
/// A month is the UTC calendar month, as the ledger records time in UTC.
/// </summary>
public static class ResearchBudgetRules
{
    public static bool Fits(decimal spent, decimal held, decimal estimate, decimal cap) => spent + held + estimate <= cap;

    public static decimal Remaining(decimal spent, decimal held, decimal cap) => Math.Max(0, cap - spent - held);

    public static DateTime MonthStart(DateTime utcNow) => new(utcNow.Year, utcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
}
