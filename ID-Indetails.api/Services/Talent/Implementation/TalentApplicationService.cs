using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Talent;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Talent;
using ID_Indetails.api.DTO.Response.Talent;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Company.Abstraction;
using ID_Indetails.api.Repositories.Talent.Abstraction;
using ID_Indetails.api.Services.Auth.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Email.Abstraction;
using ID_Indetails.api.Services.Email.Implementation;
using ID_Indetails.api.Services.Talent.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Talent.Implementation;

/// <summary>
/// The people who applied, as staff review them. Only people move an application on: nothing here decides, rejects
/// or emails on its own, and the applicant is told they weren't selected only when someone ticks it.
/// </summary>
public sealed class TalentApplicationService(
    ICurrentUser currentUser,
    IPermissionService permissions,
    ITalentRepository talent,
    TalentIntake intake,
    TalentCvStore cvs,
    ICompanyRepository company,
    IEmailSender emailSender,
    IOptions<EmailOptions> emailOptions,
    IUnitOfWork unitOfWork,
    IClock clock,
    ILogger<TalentApplicationService> logger) : ITalentApplicationService
{
    private const string NotFound = "Application not found.";
    private const string JobNotFound = "Job not found.";

    public async Task<JobApplicationsResponse> ListAsync(JobApplicationsQuery query, CancellationToken cancellationToken = default)
    {
        var jobs = await JobsAsync(cancellationToken);
        if (query.JobId is { } jobId && !jobs.ContainsKey(jobId))
        {
            throw new NotFoundException(JobNotFound);
        }

        var rows = await talent.ApplicationsAsync(query.JobId, query.Status, cancellationToken);
        var all = (await talent.ApplicationsOfAsync(rows.Select(r => r.Applicant.Id).Distinct().ToList(), cancellationToken))
            .ToLookup(a => a.ApplicantId);
        var canManage = (await permissions.GetAccessAsync(currentUser.Id, cancellationToken)).Has(PermissionCodes.TalentManage);
        return new JobApplicationsResponse(rows.Select(r => Describe(r.Application, r.Applicant, all[r.Applicant.Id].ToList(), jobs)).ToList(), canManage);
    }

    public async Task<JobApplicationResponse> GetAsync(long id, CancellationToken cancellationToken = default)
        => Describe(await RowAsync(id, cancellationToken), await JobsAsync(cancellationToken));

    public async Task<JobApplicationResponse> SetStatusAsync(long id, ApplicationStatusRequest request, CancellationToken cancellationToken = default)
    {
        var row = await RowAsync(id, cancellationToken);
        var application = row.Application;
        var jobs = await JobsAsync(cancellationToken);
        if (request.TellApplicant)
        {
            TalentRules.CheckCanTell(request.Status, application.NotSelectedEmailedAt).ThrowIfDenied();
            // sent before anything is saved: if it can't go, nothing changes and it can be tried again
            var title = application.JobPositionId is { } jobId ? jobs.GetValueOrDefault(jobId)?.Title : null;
            await SendAsync(
                TalentEmails.NotSelected(emailOptions.Value.ProductName, row.Applicant.Email, row.Applicant.Name, title, application.KeepForFuture, await ReplyToAsync(cancellationToken)),
                cancellationToken);
            application.NotSelectedEmailedAt = clock.UtcNow;
        }

        if (application.Status != request.Status)
        {
            application.Status = request.Status;
            application.StatusChangedAt = clock.UtcNow;
            application.StatusChangedById = currentUser.Id;
        }

        Touch(application);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Describe(row, jobs);
    }

    public async Task<JobApplicationResponse> SetNoteAsync(long id, ApplicationNoteRequest request, CancellationToken cancellationToken = default)
    {
        var row = await RowAsync(id, cancellationToken);
        row.Application.Note = TalentIntake.Given(request.Note);
        Touch(row.Application);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Describe(row, await JobsAsync(cancellationToken));
    }

    public async Task<JobApplicationResponse> AddAsync(StaffApplicationForm form, CancellationToken cancellationToken = default)
    {
        var jobs = await JobsAsync(cancellationToken);
        if (form.JobId is { } jobId && !jobs.ContainsKey(jobId))
        {
            throw new NotFoundException(JobNotFound);
        }

        var cv = await cvs.SaveAsync(form.Cv!, cancellationToken);
        try
        {
            await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
            var applicant = await intake.ApplicantAsync(new ApplicantDetails(form.Name, form.Email, form.Phone, form.City, form.Country), cancellationToken);
            if (TalentIntake.ApplicationFor(applicant, form.JobId) is not null)
            {
                throw Exists(form.JobId);
            }

            var application = intake.Add(applicant, form.JobId, cv);
            application.HeardFrom = TalentIntake.Given(form.HeardFrom);
            application.Source = TalentRules.StaffSource;
            application.AddedById = currentUser.Id;
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Describe(application, applicant, applicant.Applications.ToList(), jobs);
        }
        catch
        {
            await cvs.ForgetAsync([cv.Key], CancellationToken.None);
            throw;
        }
    }

    public async Task<JobApplicationResponse> ConsiderAsync(long id, ConsiderApplicationRequest request, CancellationToken cancellationToken = default)
    {
        var row = await RowAsync(id, cancellationToken);
        var jobs = await JobsAsync(cancellationToken);
        if (!jobs.ContainsKey(request.JobId))
        {
            throw new NotFoundException(JobNotFound);
        }

        if (TalentIntake.ApplicationFor(row.Applicant, request.JobId) is not null)
        {
            throw Exists(request.JobId);
        }

        var from = row.Application;
        var cv = await cvs.CopyAsync(from, cancellationToken);
        try
        {
            var application = intake.Add(row.Applicant, request.JobId, cv);
            application.EarliestStart = from.EarliestStart;
            application.ExpectedPay = from.ExpectedPay;
            application.ExpectedPayCurrency = from.ExpectedPayCurrency;
            application.PortfolioUrl = from.PortfolioUrl;
            application.HeardFrom = from.HeardFrom;
            application.Source = TalentRules.StaffSource;
            // what they agreed to covers being considered for the company's roles
            application.ConsentAt = from.ConsentAt;
            application.PrivacyNoticeVersion = from.PrivacyNoticeVersion;
            application.KeepForFuture = from.KeepForFuture;
            application.AddedById = currentUser.Id;
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return Describe(application, row.Applicant, row.Applicant.Applications.ToList(), jobs);
        }
        catch
        {
            await cvs.ForgetAsync([cv.Key], CancellationToken.None);
            throw;
        }
    }

    public async Task<CvLinkResponse> CvLinkAsync(long id, CancellationToken cancellationToken = default)
        => await cvs.LinkAsync((await RowAsync(id, cancellationToken)).Application, cancellationToken);

    public async Task DeleteApplicantAsync(long applicantId, CancellationToken cancellationToken = default)
    {
        var applicant = await talent.ApplicantAsync(applicantId, cancellationToken) ?? throw new NotFoundException("Applicant not found.");
        // the CVs first: if the store can't delete them, the applicant stays, so nothing is left behind unseen
        await cvs.DeleteAsync(applicant.Applications.Select(a => a.CvKey).ToList(), cancellationToken);
        talent.Remove(applicant);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The job's state, as keeping its applicants needs it, by id.</summary>
    public static TalentRules.Kept Kept(JobApplication a, IReadOnlyDictionary<long, JobPosition> jobs, DateOnly today)
    {
        var job = a.JobPositionId is { } id ? jobs.GetValueOrDefault(id) : null;
        return new TalentRules.Kept(
            a.JobPositionId is null,
            job is not null && (job.Status == Enums.JobPositionStatus.Draft || TalentRules.IsOpen(job.Status, job.ClosesOn, today)),
            job?.ClosedAt,
            a.SubmittedAt,
            a.KeepForFuture);
    }

    private async Task<ApplicationRow> RowAsync(long id, CancellationToken cancellationToken)
        => await talent.ApplicationAsync(id, cancellationToken) ?? throw new NotFoundException(NotFound);

    private async Task<IReadOnlyDictionary<long, JobPosition>> JobsAsync(CancellationToken cancellationToken)
        => (await talent.JobsAsync(cancellationToken)).ToDictionary(j => j.Id);

    private static ConflictException Exists(long? jobId)
        => new(ErrorCodes.ApplicationExists, jobId is null
            ? "This person is already in the general pool. Open their application instead."
            : "This person already applied to that job. Open their application instead.");

    private void Touch(JobApplication application)
    {
        application.UpdatedAt = clock.UtcNow;
        application.UpdatedById = currentUser.Id;
    }

    private async Task<string?> ReplyToAsync(CancellationToken cancellationToken)
        => (await company.GetSettingsAsync(cancellationToken: cancellationToken))?.ContactEmail;

    private async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        try
        {
            await emailSender.SendAsync(message, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "An email to an applicant couldn't be sent.");
            throw new ServiceUnavailableException(
                ErrorCodes.EmailDeliveryFailed, "The email couldn't be sent right now, so nothing was changed. Please try again in a few minutes.", exception);
        }
    }

    private JobApplicationResponse Describe(ApplicationRow row, IReadOnlyDictionary<long, JobPosition> jobs)
        => Describe(row.Application, row.Applicant, row.Applicant.Applications.ToList(), jobs);

    private JobApplicationResponse Describe(
        JobApplication a, Applicant p, IReadOnlyList<JobApplication> all, IReadOnlyDictionary<long, JobPosition> jobs)
    {
        var today = clock.CompanyToday;
        string? TitleOf(long? jobId) => jobId is { } id ? jobs.GetValueOrDefault(id)?.Title : null;
        return new JobApplicationResponse(
            a.Id, p.Id, p.Name, p.Email, p.Phone, p.City, p.Country,
            a.JobPositionId, TitleOf(a.JobPositionId), a.Status, a.Note,
            a.CvName, a.CvType, a.CvSize,
            a.EarliestStart, a.ExpectedPay, a.ExpectedPayCurrency, a.RightToWork, a.PortfolioUrl, a.HeardFrom, a.Source,
            a.KeepForFuture, a.AddedById is not null, a.SubmittedAt, a.StatusChangedAt, a.NotSelectedEmailedAt,
            TalentRules.DeleteAfter(all.Select(x => Kept(x, jobs, today)).ToList()),
            all.Where(x => x.Id != a.Id).OrderByDescending(x => x.SubmittedAt)
                .Select(x => new OtherApplicationResponse(x.Id, x.JobPositionId, TitleOf(x.JobPositionId), x.Status)).ToList());
    }
}
