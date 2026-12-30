namespace ID_Indetails.api.Enums;

/// <summary>Where a percentage of one of a site's work items came from.</summary>
public enum WorkItemReportKind
{
    /// <summary>What it was at when it was put on the site.</summary>
    Start,

    /// <summary>Said by whoever leads the site, with a reason.</summary>
    Correction,

    /// <summary>Said by someone with the hours they logged on it.</summary>
    Work,
}
