namespace ID_Indetails.api.Models;

/// <summary>
/// One row of a Design project's BOA, the running record the CEO keeps for the client: on a day, what the client asked
/// for or sent (receipts), what the studio issued (submissions), what a meeting decided, and the client's comments.
/// Every field but the day is optional; the day can be changed. Rows marked outside the agreed scope back variation
/// orders.
/// </summary>
public class BoaEntry
{
    public long Id { get; set; }

    public long ProjectId { get; set; }

    /// <summary>The company day it happened, as the CEO dates it (not when it was typed).</summary>
    public DateOnly Date { get; set; }

    public string? Receipts { get; set; }

    public string? Submissions { get; set; }

    public string? Minutes { get; set; }

    public string? ClientComments { get; set; }

    /// <summary>What the row records goes beyond what was agreed with the client: work a variation order covers.</summary>
    public bool OutsideScope { get; set; }

    public DateTime CreatedAt { get; set; }

    public long? CreatedById { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public long? UpdatedById { get; set; }

    public Project Project { get; set; } = null!;

    public User? CreatedBy { get; set; }

    public User? UpdatedBy { get; set; }
}
