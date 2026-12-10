using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Models;

/// <summary>
/// An applicant's application to one job, or to none (the general pool, "apply any time"). One per applicant and job:
/// applying again replaces the CV and answers. The CV is in the content store under <see cref="CvKey"/>, never named
/// after the file.
/// </summary>
public class JobApplication
{
    public long Id { get; set; }

    public long ApplicantId { get; set; }

    /// <summary>Null: the general pool.</summary>
    public long? JobPositionId { get; set; }

    public string CvKey { get; set; } = string.Empty;

    /// <summary>The file's name made safe, with the extension of what it really is.</summary>
    public string CvName { get; set; } = string.Empty;

    public string CvType { get; set; } = string.Empty;

    public long CvSize { get; set; }

    public DateOnly? EarliestStart { get; set; }

    /// <summary>A month's pay the applicant expects, in <see cref="ExpectedPayCurrency"/>; optional.</summary>
    public decimal? ExpectedPay { get; set; }

    public string? ExpectedPayCurrency { get; set; }

    public RightToWork? RightToWork { get; set; }

    public string? PortfolioUrl { get; set; }

    /// <summary>How they heard of the job, in their own words.</summary>
    public string? HeardFrom { get; set; }

    /// <summary>Where the link they came from was shared (the careers page's <c>?source=</c>), or <c>staff</c>.</summary>
    public string? Source { get; set; }

    /// <summary>When they agreed to the privacy notice; null for someone staff added.</summary>
    public DateTime? ConsentAt { get; set; }

    public string? PrivacyNoticeVersion { get; set; }

    /// <summary>They agreed to their CV being kept for other roles: kept 12 months rather than 6.</summary>
    public bool KeepForFuture { get; set; }

    public JobApplicationStatus Status { get; set; }

    /// <summary>Staff's own note; never shown to the applicant.</summary>
    public string? Note { get; set; }

    /// <summary>When they were emailed that they weren't selected; it is sent once.</summary>
    public DateTime? NotSelectedEmailedAt { get; set; }

    /// <summary>When they last sent it (or staff added it).</summary>
    public DateTime SubmittedAt { get; set; }

    /// <summary>The person who added it by hand, or took it from another application; null when the applicant sent it.</summary>
    public long? AddedById { get; set; }

    public DateTime? StatusChangedAt { get; set; }

    public long? StatusChangedById { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public long? UpdatedById { get; set; }
}
