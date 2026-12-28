namespace ID_Indetails.api.Enums;

/// <summary>Where one of a site's work items stands today against its dates (see <c>Business/Execution/WorkItemRules</c>).</summary>
public enum WorkItemState
{
    NotStarted,
    OnTrack,

    /// <summary>Well behind where it should be by today, its deadline still ahead.</summary>
    Behind,

    /// <summary>Its deadline has passed and it isn't done.</summary>
    Late,
    Done,
}
