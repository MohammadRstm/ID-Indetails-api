using ID_Indetails.api.Constants;

namespace ID_Indetails.api.Business.Pay;

/// <summary>
/// The roles someone held and the businesses they worked in over time, from their recorded changes: every role change,
/// manual or automatic, and every move to the other business records what it changed from and to. A change counts from its
/// day, in the company time zone. Before the first one they held what it changed from; with none, what they hold now.
/// </summary>
/// <param name="Changes">Their role changes, oldest first; changes on the same day in the order they happened.</param>
/// <param name="Moves">Their moves between Design and Execution, in the same order.</param>
public sealed record RoleHistory(
    string CurrentRole,
    IReadOnlyList<RoleHistory.Change> Changes,
    string? CurrentDomain = DomainCodes.Design,
    IReadOnlyList<RoleHistory.Change>? Moves = null)
{
    public sealed record Change(DateOnly Day, string From, string To);

    public IReadOnlyList<Change> Moves { get; } = Moves ?? [];

    public string RoleOn(DateOnly day) => HeldOn(day, Changes) ?? CurrentRole;

    public string? DomainOn(DateOnly day) => HeldOn(day, Moves) ?? CurrentDomain;

    private static string? HeldOn(DateOnly day, IReadOnlyList<Change> changes)
        => changes.LastOrDefault(c => c.Day <= day)?.To ?? changes.FirstOrDefault()?.From;

    /// <summary>
    /// Whether they were paid a fixed salary that day: as an admin or super admin (<see cref="PayRules.HasFixedSalary"/>), or
    /// outside Design, whose site staff log no hours.
    /// </summary>
    public bool HasFixedSalaryOn(DateOnly day) => PayRules.HasFixedSalary(RoleOn(day)) || DomainOn(day) != DomainCodes.Design;

    /// <summary>
    /// Whether they were paid a fixed salary on any day from <paramref name="from"/> to <paramref name="to"/>. A move undone
    /// on its own day was a mistake, so it doesn't count.
    /// </summary>
    public bool HadFixedSalary(DateOnly from, DateOnly to)
        => HasFixedSalaryOn(from)
            || Changes.Any(c => c.Day > from && c.Day <= to && PayRules.HasFixedSalary(c.To))
            || Moves.Any(m => m.Day > from && m.Day <= to && DomainOn(m.Day) != DomainCodes.Design);

    /// <summary>
    /// Whether the month containing <paramref name="day"/> is paid as a fixed salary: they were an admin, a super admin or
    /// outside Design on at least one of its days. So a promotion or a move makes its whole month fixed, a demoted admin or
    /// someone who joins Design keeps the fixed salary until the month ends, and the months before and after keep their own.
    /// </summary>
    public bool FixedSalaryMonth(DateOnly day)
    {
        var month = new DateOnly(day.Year, day.Month, 1);
        return HadFixedSalary(month, month.AddMonths(1).AddDays(-1));
    }
}
