namespace ID_Indetails.api.Enums;

/// <summary>Where a research service's search stands. Stored as snake_case.</summary>
public enum ResearchSearchStatus
{
    Queued,
    Running,
    Completed,
    Failed,
    Cancelled,

    /// <summary>The server stopped while it ran. It is never retried, so nothing is paid twice.</summary>
    Interrupted,
}
