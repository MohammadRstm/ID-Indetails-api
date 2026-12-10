using ID_Indetails.api.Business.Talent;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Talent.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Talent.Abstraction;

namespace ID_Indetails.api.Services.Talent.Implementation;

/// <summary>
/// The Talent area's upkeep (docs/talent.md, "How long applicants are kept"): jobs past their closing day close, as of
/// the day after it; applicants past their time are deleted with their CVs, the CVs first.
/// </summary>
public sealed class TalentMaintenance(
    ITalentRepository talent,
    TalentCvStore cvs,
    IUnitOfWork unitOfWork,
    IClock clock,
    ILogger<TalentMaintenance> logger) : ITalentMaintenance
{
    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        var today = clock.CompanyToday;
        var closing = await talent.JobsPastClosingAsync(today, cancellationToken);
        foreach (var job in closing)
        {
            job.Status = JobPositionStatus.Closed;
            job.ClosedAt = clock.CompanyDayStartUtc(job.ClosesOn!.Value.AddDays(1));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        var jobs = (await talent.JobsAsync(cancellationToken)).ToDictionary(j => j.Id);
        var deleted = 0;
        foreach (var applicant in await talent.ApplicantsAsync(cancellationToken))
        {
            var deleteAfter = TalentRules.DeleteAfter(applicant.Applications.Select(a => TalentApplicationService.Kept(a, jobs, today)).ToList());
            if (deleteAfter is null || deleteAfter >= today)
            {
                continue;
            }

            try
            {
                await cvs.DeleteAsync(applicant.Applications.Select(a => a.CvKey).ToList(), cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // kept until the CVs can go too; tried again on the next run
                logger.LogError(exception, "An applicant past their time couldn't have their CVs deleted.");
                continue;
            }

            talent.Remove(applicant);
            deleted++;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return closing.Count + deleted;
    }
}
