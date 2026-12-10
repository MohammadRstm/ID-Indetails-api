using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Request.Talent;

public sealed record JobRequirementRequest
{
    public string Text { get; init; } = string.Empty;

    /// <summary>A must-have; otherwise a nice-to-have.</summary>
    public bool MustHave { get; init; }
}

/// <summary>A job opening, new or changed: every field, as the form shows it. Its requirements are the whole list, in order.</summary>
public sealed record JobPositionRequest
{
    public string Title { get; init; } = string.Empty;

    public string City { get; init; } = string.Empty;

    /// <summary>One of the place directory's countries (<c>GET /api/website/places/countries</c>).</summary>
    public string Country { get; init; } = string.Empty;

    public JobWorkplace Workplace { get; init; }

    public JobContractType ContractType { get; init; }

    /// <summary>Plain text.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>A month's pay, at least; with <see cref="PayMax"/>, a range. Optional.</summary>
    public decimal? PayMin { get; init; }

    public decimal? PayMax { get; init; }

    /// <summary>Three letters ("USD"); needed with a pay.</summary>
    public string? PayCurrency { get; init; }

    /// <summary>The careers page shows the pay; otherwise it is only for staff.</summary>
    public bool PayShown { get; init; }

    public JobPortfolioRule Portfolio { get; init; }

    /// <summary>The last day it takes applications; none keeps it open until closed by hand.</summary>
    public DateOnly? ClosesOn { get; init; }

    /// <summary>Who hires for it and hears of new applications: someone who sees the Talent area. None: the caller.</summary>
    public long? OwnerId { get; init; }

    public IReadOnlyList<JobRequirementRequest> Requirements { get; init; } = [];
}

/// <summary>One job's applications, or the general pool's when <see cref="JobId"/> is left out.</summary>
public sealed record JobApplicationsQuery
{
    public long? JobId { get; init; }

    public JobApplicationStatus? Status { get; init; }
}

public sealed record ApplicationStatusRequest
{
    public JobApplicationStatus Status { get; init; }

    /// <summary>Email the applicant that they weren't selected: only with that status, and only once.</summary>
    public bool TellApplicant { get; init; }
}

public sealed record ApplicationNoteRequest
{
    /// <summary>Empty clears it.</summary>
    public string? Note { get; init; }
}

/// <summary>Puts an applicant forward for another job, with the same CV.</summary>
public sealed record ConsiderApplicationRequest
{
    public long JobId { get; init; }
}

/// <summary>
/// The careers page's form, as multipart/form-data: the fields below and the CV in <c>cv</c>. Without a job it is the
/// general "apply any time" form.
/// </summary>
public sealed record CareerApplicationForm
{
    /// <summary>The job's page address; empty for a general application.</summary>
    public string? Job { get; init; }

    public string Name { get; init; } = string.Empty;

    public string Email { get; init; } = string.Empty;

    /// <summary>A phone number, often their WhatsApp.</summary>
    public string? Phone { get; init; }

    public string? City { get; init; }

    public string? Country { get; init; }

    public DateOnly? EarliestStart { get; init; }

    public decimal? ExpectedPay { get; init; }

    public string? ExpectedPayCurrency { get; init; }

    /// <summary>Asked for a job, about the job's country; never nationality.</summary>
    public RightToWork? RightToWork { get; init; }

    public string? PortfolioUrl { get; init; }

    public string? HeardFrom { get; init; }

    /// <summary>The careers page's <c>?source=</c>, if it had one.</summary>
    public string? Source { get; init; }

    /// <summary>They agreed to the privacy notice: required.</summary>
    public bool Consent { get; init; }

    /// <summary>The version of the privacy notice the page showed.</summary>
    public string PrivacyNoticeVersion { get; init; } = string.Empty;

    /// <summary>They agree to their CV being kept for other roles (12 months rather than 6).</summary>
    public bool KeepForFuture { get; init; }

    /// <summary>The hidden field people never fill in: anything in it means a robot, and nothing is kept.</summary>
    public string? Website { get; init; }

    public IFormFile? Cv { get; init; }
}

/// <summary>Someone staff add by hand, with their CV in <c>cv</c> (multipart/form-data), to a job or the general pool.</summary>
public sealed record StaffApplicationForm
{
    public long? JobId { get; init; }

    public string Name { get; init; } = string.Empty;

    public string Email { get; init; } = string.Empty;

    public string? Phone { get; init; }

    public string? City { get; init; }

    public string? Country { get; init; }

    /// <summary>Where they came from (a referral, an agency, an event): staff's own words.</summary>
    public string? HeardFrom { get; init; }

    public IFormFile? Cv { get; init; }
}
