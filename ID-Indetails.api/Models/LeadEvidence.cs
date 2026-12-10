using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Models;

/// <summary>One short quote behind a lead: the field it supports and the page it came from.</summary>
public class LeadEvidence
{
    public long Id { get; set; }

    public long LeadId { get; set; }

    /// <summary>The lead's field it supports, such as <c>deadline</c> or <c>intent</c>.</summary>
    public string Field { get; set; } = string.Empty;

    /// <summary>At most 25 words, in the page's own language.</summary>
    public string Quote { get; set; } = string.Empty;

    public string PageUrl { get; set; } = string.Empty;

    /// <summary>The page states it, rather than it being inferred.</summary>
    public bool Confirmed { get; set; }

    public LeadEvidenceSource Source { get; set; }

    public long? RunId { get; set; }

    public DateTime CreatedAt { get; set; }

    public Lead Lead { get; set; } = null!;
}
