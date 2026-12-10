using ID_Indetails.api.DTO.Request.Talent;
using ID_Indetails.api.DTO.Response.Talent;
using ID_Indetails.api.DTO.Response.Website;

namespace ID_Indetails.api.Services.Talent.Abstraction;

/// <summary>The Talent area's job openings (docs/talent.md, "Jobs").</summary>
public interface ITalentJobService
{
    Task<JobPositionsResponse> ListAsync(CancellationToken cancellationToken = default);

    Task<JobPositionResponse> GetAsync(long id, CancellationToken cancellationToken = default);

    Task<JobPositionResponse> CreateAsync(JobPositionRequest request, CancellationToken cancellationToken = default);

    Task<JobPositionResponse> UpdateAsync(long id, JobPositionRequest request, CancellationToken cancellationToken = default);

    Task<JobPositionResponse> OpenAsync(long id, CancellationToken cancellationToken = default);

    Task<JobPositionResponse> CloseAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Only a job nobody applied to; one with applications is closed instead.</summary>
    Task DeleteAsync(long id, CancellationToken cancellationToken = default);
}

/// <summary>The people who applied (docs/talent.md, "Applicants").</summary>
public interface ITalentApplicationService
{
    Task<JobApplicationsResponse> ListAsync(JobApplicationsQuery query, CancellationToken cancellationToken = default);

    Task<JobApplicationResponse> GetAsync(long id, CancellationToken cancellationToken = default);

    Task<JobApplicationResponse> SetStatusAsync(long id, ApplicationStatusRequest request, CancellationToken cancellationToken = default);

    Task<JobApplicationResponse> SetNoteAsync(long id, ApplicationNoteRequest request, CancellationToken cancellationToken = default);

    Task<JobApplicationResponse> AddAsync(StaffApplicationForm form, CancellationToken cancellationToken = default);

    Task<JobApplicationResponse> ConsiderAsync(long id, ConsiderApplicationRequest request, CancellationToken cancellationToken = default);

    Task<CvLinkResponse> CvLinkAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Deletes the person, every application and every CV of theirs, for good.</summary>
    Task DeleteApplicantAsync(long applicantId, CancellationToken cancellationToken = default);
}

/// <summary>The careers page of the public website (docs/talent.md, "The careers page").</summary>
public interface IPublicCareersService
{
    Task<PublicCareers> JobsAsync(CancellationToken cancellationToken = default);

    Task<PublicJob> JobAsync(string slug, CancellationToken cancellationToken = default);

    Task ApplyAsync(CareerApplicationForm form, CancellationToken cancellationToken = default);
}

/// <summary>The Talent area's upkeep, run by <c>TalentCleanupJob</c>: closes jobs past their closing day and deletes applicants past their time.</summary>
public interface ITalentMaintenance
{
    /// <returns>How many jobs were closed and applicants deleted.</returns>
    Task<int> RunAsync(CancellationToken cancellationToken = default);
}
