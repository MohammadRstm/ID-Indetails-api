namespace ID_Indetails.api.Models;

/// <summary>
/// The website visits of one day that arrived through one of Hourline's tagged links, as Google Analytics counts them:
/// totals only, never anything about one visitor. Read again for the last few days each morning.
/// </summary>
public class SocialLinkVisit
{
    public long Id { get; set; }

    public DateOnly Day { get; set; }

    /// <summary><c>instagram</c> or <c>facebook</c>.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary><c>social</c> or <c>paid_social</c>.</summary>
    public string Medium { get; set; } = string.Empty;

    /// <summary>The campaign tag: <c>hl-bio</c> or <c>hl-c{id}</c>.</summary>
    public string Campaign { get; set; } = string.Empty;

    public int Sessions { get; set; }

    public int Visitors { get; set; }

    /// <summary>How often the contact form was sent in those visits (<c>generate_lead</c>).</summary>
    public int ContactSends { get; set; }

    public DateTime ReadAt { get; set; }
}
