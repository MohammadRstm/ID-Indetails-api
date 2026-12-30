using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Models;

/// <summary>
/// One Lead Search run: a search over the active objectives, a deeper look at one lead, or drafting objectives. One runs at a time, in the
/// background. What it spent is in the research cost ledger; <see cref="SpentUsd"/> is its total once it ends.
/// </summary>
public class LeadSearchRun
{
    public long Id { get; set; }

    public LeadSearchRunKind Kind { get; set; }

    /// <summary>The lead a deeper look is about.</summary>
    public long? LeadId { get; set; }

    /// <summary>The market a drafting run drafts for, with <see cref="Language"/>; both null when it drafts for the gaps.</summary>
    public string? Market { get; set; }

    public string? Language { get; set; }

    public long StartedById { get; set; }

    public ResearchSearchStatus Status { get; set; } = ResearchSearchStatus.Queued;

    public LeadSearchStopReason? StopReason { get; set; }

    /// <summary>The most it was expected to spend when it was started.</summary>
    public decimal EstimateUsd { get; set; }

    /// <summary>The most it may spend.</summary>
    public decimal CapUsd { get; set; }

    public decimal SpentUsd { get; set; }

    /// <summary>The objectives a search searched; for a drafting run, the most drafts it may add.</summary>
    public int Objectives { get; set; }

    /// <summary>How many objectives approach A ran on.</summary>
    public int ApproachA { get; set; }

    /// <summary>Distinct pages the searches returned; for a drafting run, the drafts Claude wrote.</summary>
    public int Results { get; set; }

    /// <summary>Pages triage kept; for a drafting run, the drafts added.</summary>
    public int Kept { get; set; }

    /// <summary>Pages read and checked.</summary>
    public int Checked { get; set; }

    public int Qualified { get; set; }

    public bool CancelRequested { get; set; }

    public DateTime QueuedAt { get; set; }

    public DateTime? StartedAt { get; set; }

    public DateTime? FinishedAt { get; set; }

    public Lead? Lead { get; set; }
}
