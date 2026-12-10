using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.Talent.Abstraction;

/// <summary>How many applications a job has (null: the general pool), and how many are still new.</summary>
public sealed record ApplicationCount(long? JobId, int All, int New);

/// <summary>An application with the person who sent it.</summary>
public sealed record ApplicationRow(JobApplication Application, Applicant Applicant);

public interface ITalentRepository
{
    /// <summary>Every job, newest first. Untracked, without requirements.</summary>
    Task<IReadOnlyList<JobPosition>> JobsAsync(CancellationToken cancellationToken = default);

    /// <summary>One job with its requirements. Tracked.</summary>
    Task<JobPosition?> JobAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>The jobs taking applications on <paramref name="today"/>, newest first. Untracked.</summary>
    Task<IReadOnlyList<JobPosition>> OpenJobsAsync(DateOnly today, CancellationToken cancellationToken = default);

    /// <summary>A job taking applications on <paramref name="today"/>, by its page address, with its requirements. Untracked.</summary>
    Task<JobPosition?> OpenJobAsync(string slug, DateOnly today, CancellationToken cancellationToken = default);

    /// <summary>Open jobs whose closing day is before <paramref name="today"/>. Tracked.</summary>
    Task<IReadOnlyList<JobPosition>> JobsPastClosingAsync(DateOnly today, CancellationToken cancellationToken = default);

    Task<bool> SlugTakenAsync(string slug, long? exceptId, CancellationToken cancellationToken = default);

    Task<bool> HasApplicationsAsync(long jobId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ApplicationCount>> CountsAsync(CancellationToken cancellationToken = default);

    void Add(JobPosition job);

    void Remove(JobPosition job);

    /// <summary>The applicant with this (normalized) email and their applications. Tracked.</summary>
    Task<Applicant?> ApplicantByEmailAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>One applicant with their applications. Tracked.</summary>
    Task<Applicant?> ApplicantAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>One application with its applicant and all of the applicant's applications. Tracked.</summary>
    Task<ApplicationRow?> ApplicationAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>One job's applications (the general pool's when <paramref name="jobId"/> is null), newest first. Untracked.</summary>
    Task<IReadOnlyList<ApplicationRow>> ApplicationsAsync(long? jobId, JobApplicationStatus? status, CancellationToken cancellationToken = default);

    /// <summary>Every application of these applicants. Untracked.</summary>
    Task<IReadOnlyList<JobApplication>> ApplicationsOfAsync(IReadOnlyCollection<long> applicantIds, CancellationToken cancellationToken = default);

    /// <summary>Every applicant with their applications, for the daily clean-up. Tracked.</summary>
    Task<IReadOnlyList<Applicant>> ApplicantsAsync(CancellationToken cancellationToken = default);

    /// <summary>The state of these jobs, for keeping applicants: id → (taking applications, closed at). Untracked.</summary>
    Task<IReadOnlyList<JobPosition>> JobsByIdAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default);

    void Add(Applicant applicant);

    void Remove(Applicant applicant);

    void Remove(JobApplication application);

    /// <summary>The display names of these people.</summary>
    Task<IReadOnlyDictionary<long, string>> NamesAsync(IReadOnlyCollection<long> userIds, CancellationToken cancellationToken = default);
}
