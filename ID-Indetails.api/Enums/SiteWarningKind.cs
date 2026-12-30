namespace ID_Indetails.api.Enums;

/// <summary>What an active Execution site's lead is warned about (see <c>Business/Execution/SiteWarningRules</c>).</summary>
public enum SiteWarningKind
{
    /// <summary>A deadline is a week away or less.</summary>
    DeadlineNear,
    DeadlinePassed,

    /// <summary>A work item is well behind where it should be by today.</summary>
    Behind,

    /// <summary>Nothing was logged on a work item, or said of it, for a week.</summary>
    Quiet,
}
