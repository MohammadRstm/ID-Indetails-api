namespace ID_Indetails.api.Models;

/// <summary>
/// An item's percentage said by whoever leads the site: what it was at when it was put on the site (no
/// <see cref="Reason"/>), or a correction, with why. Never edited or deleted.
/// </summary>
public class ProjectWorkItemChange
{
    public long Id { get; set; }

    public long WorkItemId { get; set; }

    public byte ProgressPct { get; set; }

    public string? Reason { get; set; }

    public DateTime ChangedAt { get; set; }

    public long ChangedById { get; set; }

    public ProjectWorkItem WorkItem { get; set; } = null!;

    public User ChangedBy { get; set; } = null!;
}
