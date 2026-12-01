using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Constants;

namespace ID_Indetails.api.Business.Projects;

/// <summary>
/// A Design project's departments: who works on it and each one's share of the price. Shares are fractions that add up
/// to exactly 1; adding or removing a department puts them back to equal. Hours are logged only by people whose
/// department is on the project. A department with hours on it stays; one an applied variation order gives money to
/// comes off once that money is given to the departments staying.
/// </summary>
public static class ProjectDepartmentRules
{
    public const int MaxReasonLength = 500;

    /// <summary>The name of a project worked on by every department (two or more).</summary>
    public const string FullFile = "Full file";

    /// <summary>A department being put on a project.</summary>
    public sealed record Candidate(long Id, string Name, string Domain);

    /// <summary>
    /// Equal shares, to four places, adding up to exactly 1: what's left after rounding down goes to the first ones,
    /// 0.0001 each (three departments get 0.3334, 0.3333, 0.3333).
    /// </summary>
    public static IReadOnlyList<decimal> EqualShares(int count)
    {
        if (count <= 0)
        {
            return [];
        }

        var each = Math.Floor(10000m / count) / 10000m;
        var left = (int)((1m - each * count) * 10000m);
        return Enumerable.Range(0, count).Select(i => i < left ? each + 0.0001m : each).ToList();
    }

    /// <summary>
    /// The departments chosen for a project: Design only, each a Design department and chosen once. None is allowed: the
    /// project then works as before departments (the app asks for them when a client project is made).
    /// </summary>
    public static RuleDenial? CheckChosen(string domain, IReadOnlyList<long> chosen, IReadOnlyCollection<Candidate> found)
    {
        if (chosen.Count == 0)
        {
            return null;
        }

        if (domain != DomainCodes.Design)
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "departmentIds", "Only Design projects have departments.");
        }

        if (chosen.Distinct().Count() != chosen.Count)
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "departmentIds", "Choose each department once.");
        }

        return chosen.All(id => found.Any(c => c.Id == id && c.Domain == DomainCodes.Design))
            ? null
            : RuleDenial.Invalid(ErrorCodes.ValidationFailed, "departmentIds", "Choose departments of Design.");
    }

    /// <summary>Departments with hours logged on the project stay on it.</summary>
    public static RuleDenial? CheckHours(IReadOnlyList<string> removedWithHours)
        => removedWithHours.Count == 0 ? null : RuleDenial.BusinessRule(ErrorCodes.DepartmentHasHours,
            $"{Names(removedWithHours)} {(removedWithHours.Count == 1 ? "has" : "have")} hours logged on this project, so {(removedWithHours.Count == 1 ? "it" : "they")} can't be taken off it.");

    /// <summary>A department removed while an applied variation order gives it money, with that order's numbers.</summary>
    public sealed record WithVariationOrders(string Department, IReadOnlyList<string> Numbers);

    /// <summary>
    /// A department an applied variation order gives money to comes off only once its money is given to the departments
    /// staying: asked for when nobody said where it goes.
    /// </summary>
    public static RuleDenial? CheckVariationOrders(IReadOnlyList<WithVariationOrders> removed)
    {
        if (removed.Count == 0)
        {
            return null;
        }

        var numbers = removed.SelectMany(r => r.Numbers).Distinct().Order().ToList();
        var orders = numbers.Count == 1 ? $"variation order {numbers[0]}" : $"variation orders {Names(numbers)}";
        return RuleDenial.BusinessRule(ErrorCodes.DepartmentHasVariationOrders,
            $"{Names(removed.Select(r => r.Department).ToList())} {(removed.Count == 1 ? "has" : "have")} money from {orders} on this project. "
            + "Choose which departments staying get it.");
    }

    /// <summary>What the removed departments had of an applied variation order, given to those staying.</summary>
    public sealed record VoMoneyToMove(long DesignVoId, string Number, decimal Amount);

    /// <summary>Where one variation order's money goes: an amount for each department staying that gets some.</summary>
    public sealed record VoMoneyMove(long DesignVoId, IReadOnlyList<(long TeamId, decimal Amount)> Amounts);

    /// <summary>
    /// Each variation order's money is given once, to departments staying on the project, each once, to the cent, adding
    /// up to what the removed departments had of it.
    /// </summary>
    public static RuleDenial? CheckVoMoves(IReadOnlyList<VoMoneyToMove> toMove, IReadOnlyCollection<long> staying, IReadOnlyList<VoMoneyMove> moves)
    {
        var ids = moves.Select(m => m.DesignVoId).ToList();
        if (ids.Distinct().Count() != ids.Count || !ids.ToHashSet().SetEquals(toMove.Select(t => t.DesignVoId)))
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "voMoney", toMove.Count == 0
                ? "No variation order money moves with this change."
                : "Say once where the money of each variation order goes.");
        }

        foreach (var move in moves)
        {
            var vo = toMove.Single(t => t.DesignVoId == move.DesignVoId);
            if (move.Amounts.Count == 0 || move.Amounts.Select(a => a.TeamId).Distinct().Count() != move.Amounts.Count
                || move.Amounts.Any(a => !staying.Contains(a.TeamId)))
            {
                return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "voMoney", $"Give {vo.Number}'s money to departments staying on the project, each once.");
            }

            if (move.Amounts.Any(a => decimal.Round(a.Amount, 2) != a.Amount))
            {
                return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "voMoney", $"Give {vo.Number}'s money to the cent.");
            }

            if (move.Amounts.Sum(a => a.Amount) != vo.Amount)
            {
                return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "voMoney", $"{vo.Number}'s amounts must add up to ${vo.Amount:N2}.");
            }
        }

        return null;
    }

    private static string Names(IReadOnlyList<string> names)
        => names.Count == 1 ? names[0] : $"{string.Join(", ", names.SkipLast(1))} and {names[^1]}";

    /// <summary>A share for each of the project's departments and only them, each 0 to 100%, adding up to exactly 100%.</summary>
    public static RuleDenial? CheckShares(IReadOnlyCollection<long> departments, IReadOnlyList<(long TeamId, decimal Share)> shares)
    {
        if (shares.Count != departments.Count || shares.Select(s => s.TeamId).Distinct().Count() != shares.Count
            || shares.Any(s => !departments.Contains(s.TeamId)))
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "shares", "Give a share to each of the project's departments, and only to them.");
        }

        if (shares.Any(s => s.Share is < 0 or > 1 || decimal.Round(s.Share, 4) != s.Share))
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "shares", "Each share is between 0% and 100%, to two decimal places.");
        }

        return shares.Sum(s => s.Share) == 1
            ? null
            : RuleDenial.Invalid(ErrorCodes.ValidationFailed, "shares", "The shares must add up to 100%.");
    }

    /// <summary>Whether a project worked on by <paramref name="departments"/> is a full file: every Design department, two or more.</summary>
    public static bool IsFullFile(IReadOnlyCollection<long> departments, IReadOnlyCollection<long> allDepartments)
        => departments.Count >= 2 && allDepartments.All(departments.Contains);

    /// <summary>
    /// Whether someone in <paramref name="department"/> logs hours on a project with <paramref name="departments"/>: a
    /// project with none takes anyone's, as before departments.
    /// </summary>
    public static bool MayLog(IReadOnlyCollection<long> departments, long? department)
        => departments.Count == 0 || department is { } d && departments.Contains(d);

    /// <summary>Someone with no department logs only on a project with none.</summary>
    public static RuleDenial NoDepartment()
        => RuleDenial.BusinessRule(ErrorCodes.DepartmentRequired,
            "You aren't in a department yet, so you can't log hours on a project with departments. Ask an admin to give you one.");
}
