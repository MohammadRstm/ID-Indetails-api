using ID_Indetails.api.Business.Talent;
using ID_Indetails.api.Business.Website;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Talent;
using ID_Indetails.api.DTO.Response.Website;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Company.Abstraction;
using ID_Indetails.api.Repositories.Talent.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Email.Abstraction;
using ID_Indetails.api.Services.Email.Implementation;
using ID_Indetails.api.Services.Geocoding.Abstraction;
using ID_Indetails.api.Services.Talent.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Talent.Implementation;

/// <summary>
/// What the website's careers page reads and sends: only jobs taking applications, and only what a candidate should
/// see (never the owner, a hidden pay or the counts). An application is kept, its owner told, and the applicant sent a
/// receipt; a form a robot filled in is dropped without a word.
/// </summary>
public sealed class PublicCareersService(
    ITalentRepository talent,
    TalentIntake intake,
    TalentCvStore cvs,
    TalentNotifier notifier,
    IPlaceDirectory directory,
    ICompanyRepository company,
    IEmailSender emailSender,
    IOptions<EmailOptions> emailOptions,
    IUnitOfWork unitOfWork,
    IClock clock,
    ILogger<PublicCareersService> logger) : IPublicCareersService
{
    public async Task<PublicCareers> JobsAsync(CancellationToken cancellationToken = default)
        => new((await talent.OpenJobsAsync(clock.CompanyToday, cancellationToken)).Select(Summary).ToList());

    public async Task<PublicJob> JobAsync(string slug, CancellationToken cancellationToken = default)
    {
        var job = await talent.OpenJobAsync(slug, clock.CompanyToday, cancellationToken)
            ?? throw new NotFoundException("This job isn't open. You can still send a general application.");
        var requirements = job.Requirements.OrderBy(r => r.Position).ToList();
        return new PublicJob(
            Summary(job),
            job.Description,
            requirements.Where(r => r.MustHave).Select(r => r.Text).ToList(),
            requirements.Where(r => !r.MustHave).Select(r => r.Text).ToList(),
            job.Portfolio);
    }

    public async Task ApplyAsync(CareerApplicationForm form, CancellationToken cancellationToken = default)
    {
        if (WebsiteContactRules.IsRobot(form.Website))
        {
            return;
        }

        var job = string.IsNullOrEmpty(form.Job) ? null : await OpenJobAsync(form.Job, cancellationToken);
        CheckAnswers(form, job);

        var cv = await cvs.SaveAsync(form.Cv!, cancellationToken);
        string? replaced;
        Applicant applicant;
        try
        {
            await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
            applicant = await intake.ApplicantAsync(new ApplicantDetails(form.Name, form.Email, form.Phone, form.City, form.Country), cancellationToken);
            var since = clock.UtcNow.AddDays(-1);
            var application = TalentIntake.ApplicationFor(applicant, job?.Id);
            if (applicant.Applications.Count(a => a.SubmittedAt > since && a != application) >= TalentRules.MaxApplicationsPerDay)
            {
                throw new BusinessRuleException(ErrorCodes.ApplicationLimit, "You've sent as many applications as you can today. Please try again tomorrow.");
            }

            // applying again to the same job replaces the CV and answers, and brings back an application they withdrew
            replaced = application is null ? null : intake.Attach(application, cv);
            application ??= intake.Add(applicant, job?.Id, cv);
            if (application.Status == JobApplicationStatus.Withdrew)
            {
                application.Status = JobApplicationStatus.New;
            }

            application.EarliestStart = form.EarliestStart;
            application.ExpectedPay = form.ExpectedPay;
            application.ExpectedPayCurrency = form.ExpectedPay is null ? null : form.ExpectedPayCurrency;
            application.RightToWork = form.RightToWork;
            application.PortfolioUrl = job?.Portfolio == JobPortfolioRule.NotAsked ? null : TalentIntake.Given(form.PortfolioUrl);
            application.HeardFrom = TalentIntake.Given(form.HeardFrom);
            application.Source = TalentIntake.Given(form.Source) ?? application.Source;
            application.ConsentAt = clock.UtcNow;
            application.PrivacyNoticeVersion = form.PrivacyNoticeVersion.Trim();
            application.KeepForFuture = form.KeepForFuture;
            // sent by the applicant now, even if staff had added them before
            application.AddedById = null;
            application.UpdatedAt = clock.UtcNow;
            await notifier.ApplicationArrivedAsync(job, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await cvs.ForgetAsync([cv.Key], CancellationToken.None);
            throw;
        }

        if (replaced is not null)
        {
            await cvs.ForgetAsync([replaced], CancellationToken.None);
        }

        await SendReceiptAsync(applicant, job, cancellationToken);
    }

    private async Task<JobPosition> OpenJobAsync(string slug, CancellationToken cancellationToken)
        => await talent.OpenJobAsync(slug, clock.CompanyToday, cancellationToken)
            ?? throw new BusinessRuleException(ErrorCodes.JobClosed, "This job no longer takes applications. You can still send a general application.");

    /// <summary>What a job's own form asks for: the right to work in its country, and a portfolio when it requires one.</summary>
    private static void CheckAnswers(CareerApplicationForm form, JobPosition? job)
    {
        if (job is null)
        {
            return;
        }

        if (form.RightToWork is null)
        {
            throw new RequestValidationException(ErrorCodes.ValidationFailed, "rightToWork", $"Say whether you can work in {job.Country}.");
        }

        if (job.Portfolio == JobPortfolioRule.Required && string.IsNullOrWhiteSpace(form.PortfolioUrl))
        {
            throw new RequestValidationException(ErrorCodes.ValidationFailed, "portfolioUrl", "This job asks for a link to your portfolio.");
        }
    }

    /// <summary>The receipt is a courtesy: the application is kept whether or not it can be sent.</summary>
    private async Task SendReceiptAsync(Applicant applicant, JobPosition? job, CancellationToken cancellationToken)
    {
        try
        {
            var replyTo = (await company.GetSettingsAsync(cancellationToken: cancellationToken))?.ContactEmail;
            await emailSender.SendAsync(
                TalentEmails.Received(emailOptions.Value.ProductName, applicant.Email, applicant.Name, job?.Title, replyTo), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "An applicant's receipt couldn't be emailed.");
        }
    }

    private PublicJobSummary Summary(JobPosition j)
        => new(
            j.Slug,
            j.Title,
            j.City,
            j.Country,
            directory.Country(j.Country)?.Code ?? string.Empty,
            j.Workplace,
            j.ContractType,
            j.PayShown && j.PayCurrency is not null ? new PublicJobPay(j.PayMin, j.PayMax, j.PayCurrency) : null,
            j.ClosesOn,
            j.OpenedAt ?? j.CreatedAt);
}
