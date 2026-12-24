namespace ID_Indetails.api.Models;

/// <summary>
/// Logged time a super admin refused. The refused stretch is a work entry of its own, soft-deleted, so it counts nowhere;
/// what they kept of the log stays in live entries. Kept for good, with who undid it.
/// </summary>
public class WorkEntryRefusal
{
    public long Id { get; set; }

    /// <summary>The refused stretch: deleted while the refusal stands, live again once it is undone.</summary>
    public long WorkEntryId { get; set; }

    /// <summary>The times of the log it was cut from, as they were before the refusal.</summary>
    public DateTime LogStartedAt { get; set; }

    public DateTime LogEndedAt { get; set; }

    /// <summary>Shown to whoever logged the time.</summary>
    public string Reason { get; set; } = string.Empty;

    public long RefusedById { get; set; }

    public DateTime RefusedAt { get; set; }

    /// <summary>Who let the time be logged again, at the refusal or later. Null while it is blocked.</summary>
    public long? RelogOpenedById { get; set; }

    public DateTime? RelogOpenedAt { get; set; }

    public long? UndoneById { get; set; }

    public DateTime? UndoneAt { get; set; }

    public WorkEntry WorkEntry { get; set; } = null!;

    public User RefusedBy { get; set; } = null!;
}
