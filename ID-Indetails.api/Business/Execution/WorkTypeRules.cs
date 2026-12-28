using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Constants;

namespace ID_Indetails.api.Business.Execution;

/// <summary>
/// The kinds of work a site may have: one list for all of Execution. Names are unique whatever their case, archived ones
/// included. Sites point at a type by its id, so a renamed one reads the same everywhere.
/// </summary>
public static class WorkTypeRules
{
    public const int MaxName = 60;

    /// <summary>
    /// Whether a site may have a type: it must exist, and an archived one can't be newly picked, though a site that has
    /// it keeps it.
    /// </summary>
    /// <param name="field">The request field that named the type.</param>
    public static RuleDenial? CheckPickable(bool exists, bool archived, bool alreadyHasIt, string field)
        => !exists
            ? RuleDenial.Invalid(ErrorCodes.ValidationFailed, field, "This work type doesn't exist.")
            : archived && !alreadyHasIt
                ? RuleDenial.BusinessRule(ErrorCodes.WorkTypeArchived, "This work type is archived: pick another one.")
                : null;

    /// <summary>Only a type no site ever had can be deleted: any other is archived, so what was reported on it stays.</summary>
    public static RuleDenial? CheckDeletable(bool inUse)
        => inUse
            ? RuleDenial.BusinessRule(ErrorCodes.WorkTypeInUse, "Sites have this work type, so it can't be deleted. Archive it instead.")
            : null;

    /// <summary>A new type goes last.</summary>
    public static int NextPosition(IEnumerable<int> existing) => existing.DefaultIfEmpty(0).Max() + 1;

    /// <summary>A new order lists exactly the types that can be picked now, each once.</summary>
    public static RuleDenial? CheckOrder(IEnumerable<long> current, IReadOnlyList<long> order)
    {
        var have = current.ToHashSet();
        return order.Count == have.Count && order.Distinct().Count() == order.Count && order.All(have.Contains)
            ? null
            : RuleDenial.BusinessRule(ErrorCodes.WorkTypeOrderStale, "The work types changed since you looked: one was added or archived. Your new order wasn't saved.");
    }
}
