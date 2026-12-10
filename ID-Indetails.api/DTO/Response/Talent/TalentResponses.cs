using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Response.Talent;

public sealed record JobRequirementResponse(long Id, string Text, bool MustHave);

/// <param name="TakingApplications">Open and its closing day not passed: the careers page shows it.</param>
/// <param name="Applications">Every application to it; <paramref name="NewApplications"/> those nobody has moved on yet.</param>
public sealed record JobPositionSummaryResponse(
    long Id,
    string Title,
    string Slug,
    string City,
    string Country,
    JobWorkplace Workplace,
    JobContractType ContractType,
    JobPositionStatus Status,
    bool TakingApplications,
    DateOnly? ClosesOn,
    DateTime? OpenedAt,
    DateTime? ClosedAt,
    long? OwnerId,
    string? OwnerName,
    int Applications,
    int NewApplications);

/// <param name="Revision">Goes up when the title, description or requirements change.</param>
public sealed record JobPositionResponse(
    JobPositionSummaryResponse Summary,
    string Description,
    decimal? PayMin,
    decimal? PayMax,
    string? PayCurrency,
    bool PayShown,
    JobPortfolioRule Portfolio,
    int Revision,
    IReadOnlyList<JobRequirementResponse> Requirements,
    DateTime CreatedAt,
    DateTime? UpdatedAt);

/// <param name="GeneralApplications">The general pool ("apply any time"), and <paramref name="NewGeneralApplications"/> of them still new.</param>
public sealed record JobPositionsResponse(
    IReadOnlyList<JobPositionSummaryResponse> Jobs,
    int GeneralApplications,
    int NewGeneralApplications,
    bool CanManage);

/// <summary>Another application of the same person, to another job or the general pool.</summary>
public sealed record OtherApplicationResponse(long Id, long? JobId, string? JobTitle, JobApplicationStatus Status);

/// <param name="StaffAdded">Added by hand, or taken from another application, rather than sent by the applicant.</param>
/// <param name="DeleteAfter">The day after which the applicant and their CVs are deleted; null while a job they applied to is open.</param>
public sealed record JobApplicationResponse(
    long Id,
    long ApplicantId,
    string Name,
    string Email,
    string? Phone,
    string? City,
    string? Country,
    long? JobId,
    string? JobTitle,
    JobApplicationStatus Status,
    string? Note,
    string CvName,
    string CvType,
    long CvSize,
    DateOnly? EarliestStart,
    decimal? ExpectedPay,
    string? ExpectedPayCurrency,
    RightToWork? RightToWork,
    string? PortfolioUrl,
    string? HeardFrom,
    string? Source,
    bool KeepForFuture,
    bool StaffAdded,
    DateTime SubmittedAt,
    DateTime? StatusChangedAt,
    DateTime? NotSelectedEmailedAt,
    DateOnly? DeleteAfter,
    IReadOnlyList<OtherApplicationResponse> OtherApplications);

public sealed record JobApplicationsResponse(IReadOnlyList<JobApplicationResponse> Applications, bool CanManage);

/// <summary>A short-lived link that opens the CV (a PDF or picture) or downloads it (a Word file).</summary>
public sealed record CvLinkResponse(string Url, DateTime ExpiresAt);
