namespace ID_Indetails.api.Enums;

/// <summary>Where a "Plan with Proton" run stands. Stored as snake_case.</summary>
public enum SocialPlanRunStatus
{
    /// <summary>Started, waiting for the background worker.</summary>
    Queued,

    Running,

    /// <summary>Every campaign was planned.</summary>
    Done,

    /// <summary>At least one campaign couldn't be planned.</summary>
    Failed,

    /// <summary>Someone stopped it; the campaigns not yet planned were skipped.</summary>
    Stopped,
}

/// <summary>Where one campaign of a "Plan with Proton" run stands. Stored as snake_case.</summary>
public enum SocialPlanCampaignStatus
{
    Queued,

    Running,

    Done,

    Failed,

    /// <summary>Not planned: the run was stopped, or ended before it.</summary>
    Skipped,
}
