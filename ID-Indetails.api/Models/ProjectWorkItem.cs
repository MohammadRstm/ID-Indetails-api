namespace ID_Indetails.api.Models;

/// <summary>
/// One of an Execution site's work types: when it should be done, how much of the site it is, and how far along it is.
/// The site's progress comes from its items. Taken off the site, the row stays with <see cref="RemovedAt"/> set, so what
/// was reported on it is kept; put back, the same row is used again.
/// </summary>
public class ProjectWorkItem
{
    public long Id { get; set; }

    public long ProjectId { get; set; }

    public long WorkTypeId { get; set; }

    /// <summary>When it should start; null when nobody said.</summary>
    public DateOnly? StartsOn { get; set; }

    /// <summary>When it should be done, on or before the site's own deadline.</summary>
    public DateOnly Deadline { get; set; }

    /// <summary>Its part of the site, a fraction (0.25 is 25%). The live items of a site add up to 1.</summary>
    public decimal Weight { get; set; }

    /// <summary>How far along it is, 0–100: the latest percentage said for it, with hours or by a correction, cached.</summary>
    public byte ProgressPct { get; set; }

    public DateTime CreatedAt { get; set; }

    public long CreatedById { get; set; }

    /// <summary>Null while it is one of the site's items.</summary>
    public DateTime? RemovedAt { get; set; }

    public Project Project { get; set; } = null!;

    public WorkType WorkType { get; set; } = null!;
}
