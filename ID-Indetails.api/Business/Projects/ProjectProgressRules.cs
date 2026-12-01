using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Projects;

/// <summary>
/// A project's progress set by hand: a whole percentage, 0 to 100, on a project still open or on hold. A closed one's
/// follows its requirements.
/// </summary>
public static class ProjectProgressRules
{
    public static RuleDenial? CheckSettable(ProjectStatus status)
        => status is ProjectStatus.Completed or ProjectStatus.Archived
            ? RuleDenial.BusinessRule(ErrorCodes.ProjectClosed, "A completed or archived project's progress follows its requirements: reopen it to set it by hand.")
            : null;
}
