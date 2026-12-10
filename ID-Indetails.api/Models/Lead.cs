using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Models;

/// <summary>
/// One web page Lead Search read and checked, and what the company decided about it. Only what the check read on the page
/// is kept: the address, the label, dates and short quotes (<see cref="LeadEvidence"/>), never the provider's text or the
/// page itself. A page is checked once, even when it failed, so it is never paid for twice. A private person is kept as
/// <see cref="PrivatePerson"/>, with no name or contact.
/// </summary>
public class Lead
{
    public long Id { get; set; }

    public string Url { get; set; } = string.Empty;

    /// <summary>The address in canonical form, which is how two links to the same page are told apart.</summary>
    public string UrlKey { get; set; } = string.Empty;

    /// <summary>SHA-256 of <see cref="UrlKey"/> in hex, unique, since the key itself is too long to index.</summary>
    public string UrlHash { get; set; } = string.Empty;

    public string? Organisation { get; set; }

    public bool PrivatePerson { get; set; }

    public string? Description { get; set; }

    public LeadService? Service { get; set; }

    /// <summary>The market's two-letter country code, when the page is in one of the company's markets.</summary>
    public string? Market { get; set; }

    public string? City { get; set; }

    public string? Language { get; set; }

    public LeadStage Stage { get; set; } = LeadStage.Unknown;

    public LeadIntent Intent { get; set; } = LeadIntent.None;

    public LeadLabel Label { get; set; }

    public string? LabelReason { get; set; }

    public DateOnly? PublishedOn { get; set; }

    public LeadDateSource? DateSource { get; set; }

    public DateOnly? Deadline { get; set; }

    /// <summary>Intent × stage × freshness, out of 100.</summary>
    public decimal Score { get; set; }

    public LeadStatus Status { get; set; } = LeadStatus.New;

    /// <summary>The existing client the organisation matched, compared inside Hourline only.</summary>
    public long? ClientId { get; set; }

    public LeadClientMatch? ClientMatch { get; set; }

    public string? Note { get; set; }

    public long? DecidedById { get; set; }

    public DateTime? DecidedAt { get; set; }

    /// <summary>When a deeper look last finished on it.</summary>
    public DateTime? LookedIntoAt { get; set; }

    /// <summary>What the last deeper look concluded, in a few sentences.</summary>
    public string? DeeperLookNote { get; set; }

    public DateTime CheckedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public Client? Client { get; set; }

    public ICollection<LeadEvidence> Evidence { get; set; } = [];

    public ICollection<LeadHit> Hits { get; set; } = [];
}
