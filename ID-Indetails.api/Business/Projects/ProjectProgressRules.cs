using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Projects;

/// <summary>
/// A Design project's progress set by hand: a whole percentage, 0 to 100, on a project still open or on hold. A closed
/// one's follows its requirements. An Execution site's comes from its work types alone.
/// </summary>
public static class ProjectProgressRules
{
    public static RuleDenial? CheckSettable(string domain, ProjectStatus status)
    {
        if (domain == DomainCodes.Execution)
        {
            return RuleDenial.BusinessRule(ErrorCodes.NotForThisDomain,
                "A site's progress comes from its work types: correct one of them on its Timeline instead.");
        }

        return status is ProjectStatus.Completed or ProjectStatus.Archived
            ? RuleDenial.BusinessRule(ErrorCodes.ProjectClosed, "A completed or archived project's progress follows its requirements: reopen it to set it by hand.")
            : null;
    }
}
