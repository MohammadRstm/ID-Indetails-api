using ID_Indetails.api.Business.Talent;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Talent.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;

namespace ID_Indetails.api.Services.Talent.Implementation;

/// <summary>Who someone says they are, as a form gives it.</summary>
public sealed record ApplicantDetails(string Name, string Email, string? Phone, string? City, string? Country);

/// <summary>
/// Files an application under its applicant, found by email (docs/talent.md, "One person, many applications"): a new
/// address is a new applicant; a known one is updated with what they gave this time. Staged: the caller saves.
/// </summary>
public sealed class TalentIntake(ITalentRepository talent, IClock clock)
{
    /// <summary>The applicant with this email, as now given, created if new.</summary>
    public async Task<Applicant> ApplicantAsync(ApplicantDetails details, CancellationToken cancellationToken)
    {
        var email = TalentRules.NormalizeEmail(details.Email);
        var applicant = await talent.ApplicantByEmailAsync(email, cancellationToken);
        if (applicant is null)
        {
            applicant = new Applicant { Email = email, CreatedAt = clock.UtcNow };
            talent.Add(applicant);
        }

        applicant.Name = details.Name.Trim();
        applicant.Phone = Given(details.Phone) ?? applicant.Phone;
        applicant.City = Given(details.City) ?? applicant.City;
        applicant.Country = Given(details.Country) ?? applicant.Country;
        applicant.UpdatedAt = clock.UtcNow;
        return applicant;
    }

    /// <summary>The applicant's application for <paramref name="jobId"/> (null: the general pool), or null.</summary>
    public static JobApplication? ApplicationFor(Applicant applicant, long? jobId)
        => applicant.Applications.FirstOrDefault(a => a.JobPositionId == jobId);

    /// <summary>A new application with this CV, still new; the caller fills in the answers.</summary>
    public JobApplication Add(Applicant applicant, long? jobId, StoredCv cv)
    {
        var application = new JobApplication { JobPositionId = jobId, Status = JobApplicationStatus.New };
        Attach(application, cv);
        applicant.Applications.Add(application);
        return application;
    }

    /// <summary>Puts this CV on the application and dates it now; returns the key of the CV it replaced, to delete once saved.</summary>
    public string? Attach(JobApplication application, StoredCv cv)
    {
        var replaced = application.CvKey.Length > 0 ? application.CvKey : null;
        application.CvKey = cv.Key;
        application.CvName = cv.Name;
        application.CvType = cv.Type;
        application.CvSize = cv.Size;
        application.SubmittedAt = clock.UtcNow;
        return replaced;
    }

    public static string? Given(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
