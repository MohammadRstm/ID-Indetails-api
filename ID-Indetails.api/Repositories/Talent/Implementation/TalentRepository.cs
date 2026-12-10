using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Talent.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.Talent.Implementation;

public sealed class TalentRepository(IdIndetailsDbContext db) : ITalentRepository
{
    public async Task<IReadOnlyList<JobPosition>> JobsAsync(CancellationToken cancellationToken = default)
        => await db.JobPositions.AsNoTracking().OrderByDescending(j => j.Id).ToListAsync(cancellationToken);

    public Task<JobPosition?> JobAsync(long id, CancellationToken cancellationToken = default)
        => db.JobPositions.Include(j => j.Requirements).SingleOrDefaultAsync(j => j.Id == id, cancellationToken);

    public async Task<IReadOnlyList<JobPosition>> OpenJobsAsync(DateOnly today, CancellationToken cancellationToken = default)
        => await OpenOn(today).AsNoTracking().OrderByDescending(j => j.OpenedAt).ThenByDescending(j => j.Id).ToListAsync(cancellationToken);

    public Task<JobPosition?> OpenJobAsync(string slug, DateOnly today, CancellationToken cancellationToken = default)
        => OpenOn(today).AsNoTracking().Include(j => j.Requirements).SingleOrDefaultAsync(j => j.Slug == slug, cancellationToken);

    public async Task<IReadOnlyList<JobPosition>> JobsPastClosingAsync(DateOnly today, CancellationToken cancellationToken = default)
        => await db.JobPositions.Where(j => j.Status == JobPositionStatus.Open && j.ClosesOn < today).ToListAsync(cancellationToken);

    public Task<bool> SlugTakenAsync(string slug, long? exceptId, CancellationToken cancellationToken = default)
        => db.JobPositions.AnyAsync(j => j.Slug == slug && j.Id != exceptId, cancellationToken);

    public Task<bool> HasApplicationsAsync(long jobId, CancellationToken cancellationToken = default)
        => db.JobApplications.AnyAsync(a => a.JobPositionId == jobId, cancellationToken);

    public async Task<IReadOnlyList<ApplicationCount>> CountsAsync(CancellationToken cancellationToken = default)
        => await db.JobApplications
            .GroupBy(a => a.JobPositionId)
            .Select(g => new ApplicationCount(g.Key, g.Count(), g.Count(a => a.Status == JobApplicationStatus.New)))
            .ToListAsync(cancellationToken);

    public void Add(JobPosition job) => db.JobPositions.Add(job);

    public void Remove(JobPosition job) => db.JobPositions.Remove(job);

    public Task<Applicant?> ApplicantByEmailAsync(string email, CancellationToken cancellationToken = default)
        => db.Applicants.Include(a => a.Applications).SingleOrDefaultAsync(a => a.Email == email, cancellationToken);

    public Task<Applicant?> ApplicantAsync(long id, CancellationToken cancellationToken = default)
        => db.Applicants.Include(a => a.Applications).SingleOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<ApplicationRow?> ApplicationAsync(long id, CancellationToken cancellationToken = default)
    {
        var applicant = await db.Applicants.Include(a => a.Applications).SingleOrDefaultAsync(a => a.Applications.Any(x => x.Id == id), cancellationToken);
        return applicant is null ? null : new ApplicationRow(applicant.Applications.Single(a => a.Id == id), applicant);
    }

    public async Task<IReadOnlyList<ApplicationRow>> ApplicationsAsync(
        long? jobId, JobApplicationStatus? status, CancellationToken cancellationToken = default)
        => (await db.JobApplications.AsNoTracking()
                .Where(a => a.JobPositionId == jobId && (status == null || a.Status == status))
                .Join(db.Applicants.AsNoTracking(), a => a.ApplicantId, p => p.Id, (a, p) => new { a, p })
                .OrderByDescending(x => x.a.SubmittedAt)
                .ToListAsync(cancellationToken))
            .Select(x => new ApplicationRow(x.a, x.p))
            .ToList();

    public async Task<IReadOnlyList<JobApplication>> ApplicationsOfAsync(IReadOnlyCollection<long> applicantIds, CancellationToken cancellationToken = default)
        => await db.JobApplications.AsNoTracking().Where(a => applicantIds.Contains(a.ApplicantId)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Applicant>> ApplicantsAsync(CancellationToken cancellationToken = default)
        => await db.Applicants.Include(a => a.Applications).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<JobPosition>> JobsByIdAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default)
        => await db.JobPositions.AsNoTracking().Where(j => ids.Contains(j.Id)).ToListAsync(cancellationToken);

    public void Add(Applicant applicant) => db.Applicants.Add(applicant);

    public void Remove(Applicant applicant) => db.Applicants.Remove(applicant);

    public void Remove(JobApplication application) => db.JobApplications.Remove(application);

    public async Task<IReadOnlyDictionary<long, string>> NamesAsync(IReadOnlyCollection<long> userIds, CancellationToken cancellationToken = default)
        => (await db.Users
                .AsNoTracking()
                .Where(u => userIds.Contains(u.Id))
                .Select(u => new { u.Id, u.FirstName, u.LastName, u.Email })
                .ToListAsync(cancellationToken))
            .ToDictionary(u => u.Id, u => PersonName.Of(u.FirstName, u.LastName, u.Email));

    // a job whose closing day has passed takes nothing, even before the daily clean-up closes it
    private IQueryable<JobPosition> OpenOn(DateOnly today)
        => db.JobPositions.Where(j => j.Status == JobPositionStatus.Open && (j.ClosesOn == null || j.ClosesOn >= today));
}
