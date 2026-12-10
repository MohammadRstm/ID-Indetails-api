using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Models;

/// <summary>
/// A job opening the Talent area posts on the website's careers page (docs/talent.md). Its pay is a month's, in
/// <see cref="PayCurrency"/>, and only shown on the website when <see cref="PayShown"/>.
/// </summary>
public class JobPosition
{
    public long Id { get; set; }

    /// <summary>The page address on the website, /careers/{slug}. Fixed once the job has been opened, so shared links keep working.</summary>
    public string Slug { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string City { get; set; } = string.Empty;

    /// <summary>A country of the place directory's list, by name.</summary>
    public string Country { get; set; } = string.Empty;

    public JobWorkplace Workplace { get; set; }

    public JobContractType ContractType { get; set; }

    /// <summary>Plain text.</summary>
    public string Description { get; set; } = string.Empty;

    public decimal? PayMin { get; set; }

    public decimal? PayMax { get; set; }

    /// <summary>Set whenever <see cref="PayMin"/> or <see cref="PayMax"/> is.</summary>
    public string? PayCurrency { get; set; }

    public bool PayShown { get; set; }

    public JobPortfolioRule Portfolio { get; set; }

    public JobPositionStatus Status { get; set; }

    /// <summary>The last day it takes applications; it closes the day after. Null: open until closed by hand.</summary>
    public DateOnly? ClosesOn { get; set; }

    public DateTime? OpenedAt { get; set; }

    public DateTime? ClosedAt { get; set; }

    /// <summary>Who is told of new applications: the person hiring for it.</summary>
    public long? OwnerId { get; set; }

    /// <summary>Goes up whenever the title, description or requirements change, so an assessment made before is known to be out of date.</summary>
    public int Revision { get; set; }

    public DateTime CreatedAt { get; set; }

    public long? CreatedById { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public long? UpdatedById { get; set; }

    public ICollection<JobRequirement> Requirements { get; set; } = new List<JobRequirement>();
}
