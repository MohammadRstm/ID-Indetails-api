using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Constants;

namespace ID_Indetails.api.Business.Company;

/// <summary>
/// The company's project types: one list for the whole company, which a project may carry one of. Names are unique
/// whatever their case, archived ones included.
/// </summary>
public static class ProjectTypeRules
{
    public const int MaxName = 60;

    /// <summary>
    /// Whether a project may carry a type: it must exist, and an archived one can't be newly picked, though a project
    /// that already carries it keeps it.
    /// </summary>
    /// <param name="field">The request field that named the type, for a type that doesn't exist.</param>
    public static RuleDenial? CheckPickable(bool exists, bool archived, bool alreadyHasIt, string field)
        => !exists
            ? RuleDenial.Invalid(ErrorCodes.ValidationFailed, field, "This project type doesn't exist.")
            : archived && !alreadyHasIt
                ? RuleDenial.BusinessRule(ErrorCodes.ProjectTypeArchived, "This project type is archived: pick another one.")
                : null;

    /// <summary>Only a type no project carries can be deleted: one in use is archived instead.</summary>
    public static RuleDenial? CheckDeletable(bool inUse)
        => inUse
            ? RuleDenial.BusinessRule(ErrorCodes.ProjectTypeInUse, "Projects carry this type, so it can't be deleted. Archive it instead.")
            : null;

    /// <summary>A new type goes last.</summary>
    public static int NextPosition(IEnumerable<int> existing) => existing.DefaultIfEmpty(0).Max() + 1;

    /// <summary>A new order lists exactly the types that can be picked now, each once.</summary>
    public static RuleDenial? CheckOrder(IEnumerable<long> current, IReadOnlyList<long> order)
    {
        var have = current.ToHashSet();
        return order.Count == have.Count && order.Distinct().Count() == order.Count && order.All(have.Contains)
            ? null
            : RuleDenial.BusinessRule(ErrorCodes.ProjectTypeOrderStale, "The project types changed since you looked: one was added or archived. Your new order wasn't saved.");
    }
}
