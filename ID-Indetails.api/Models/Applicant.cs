namespace ID_Indetails.api.Models;

/// <summary>
/// A person who applied, or whom staff added, known by their email: applying again updates them rather than adding
/// someone new. They are deleted, with their applications and CVs, when the last of those is past its time
/// (<c>TalentRules.DeleteAfter</c>) or when they ask.
/// </summary>
public class Applicant
{
    public long Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Trimmed and lower case; one applicant per address.</summary>
    public string Email { get; set; } = string.Empty;

    public string? Phone { get; set; }

    public string? City { get; set; }

    public string? Country { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public ICollection<JobApplication> Applications { get; set; } = new List<JobApplication>();
}
