using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Talent;
using ID_Indetails.api.Business.Website;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Talent;
using ID_Indetails.api.DTO.Response.Talent;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Talent.Abstraction;
using ID_Indetails.api.Services.Auth.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Geocoding.Abstraction;
using ID_Indetails.api.Services.Talent.Abstraction;

namespace ID_Indetails.api.Services.Talent.Implementation;

/// <summary>
/// Job openings (<see cref="TalentRules"/>). A job is written as a draft, opened onto the careers page, and closed by
/// hand or the day after its closing day. Its page address follows its title until it first opens, then stays.
/// </summary>
public sealed class TalentJobService(
    ICurrentUser currentUser,
    IPermissionService permissions,
    ITalentRepository talent,
    IPlaceDirectory directory,
    IUnitOfWork unitOfWork,
    IClock clock) : ITalentJobService
{
    private const string NotFound = "Job not found.";

    public async Task<JobPositionsResponse> ListAsync(CancellationToken cancellationToken = default)
    {
        var jobs = await talent.JobsAsync(cancellationToken);
        var counts = await talent.CountsAsync(cancellationToken);
        var owners = await talent.NamesAsync(jobs.Where(j => j.OwnerId is not null).Select(j => j.OwnerId!.Value).Distinct().ToList(), cancellationToken);
        var general = counts.FirstOrDefault(c => c.JobId is null);
        var canManage = (await permissions.GetAccessAsync(currentUser.Id, cancellationToken)).Has(PermissionCodes.TalentManage);
        return new JobPositionsResponse(
            jobs.Select(j => Summary(j, counts, owners, clock.CompanyToday)).ToList(), general?.All ?? 0, general?.New ?? 0, canManage);
    }

    public async Task<JobPositionResponse> GetAsync(long id, CancellationToken cancellationToken = default)
        => await DescribeAsync(await talent.JobAsync(id, cancellationToken) ?? throw new NotFoundException(NotFound), cancellationToken);

    public async Task<JobPositionResponse> CreateAsync(JobPositionRequest request, CancellationToken cancellationToken = default)
    {
        var job = new JobPosition { Status = JobPositionStatus.Draft, CreatedAt = clock.UtcNow, CreatedById = currentUser.Id };
        await FillAsync(job, request, cancellationToken);
        talent.Add(job);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await DescribeAsync(job, cancellationToken);
    }

    public async Task<JobPositionResponse> UpdateAsync(long id, JobPositionRequest request, CancellationToken cancellationToken = default)
    {
        var job = await talent.JobAsync(id, cancellationToken) ?? throw new NotFoundException(NotFound);
        await FillAsync(job, request, cancellationToken);
        job.UpdatedAt = clock.UtcNow;
        job.UpdatedById = currentUser.Id;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await DescribeAsync(job, cancellationToken);
    }

    public async Task<JobPositionResponse> OpenAsync(long id, CancellationToken cancellationToken = default)
    {
        var job = await talent.JobAsync(id, cancellationToken) ?? throw new NotFoundException(NotFound);
        if (!TalentRules.IsOpen(job.Status, job.ClosesOn, clock.CompanyToday))
        {
            TalentRules.CheckCanOpen(job.Requirements.Count(r => r.MustHave), job.ClosesOn, clock.CompanyToday).ThrowIfDenied();
            job.Status = JobPositionStatus.Open;
            job.OpenedAt = clock.UtcNow;
            job.ClosedAt = null;
            Touch(job);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return await DescribeAsync(job, cancellationToken);
    }

    public async Task<JobPositionResponse> CloseAsync(long id, CancellationToken cancellationToken = default)
    {
        var job = await talent.JobAsync(id, cancellationToken) ?? throw new NotFoundException(NotFound);
        if (job.Status == JobPositionStatus.Open)
        {
            job.Status = JobPositionStatus.Closed;
            job.ClosedAt = clock.UtcNow;
            Touch(job);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return await DescribeAsync(job, cancellationToken);
    }

    public async Task DeleteAsync(long id, CancellationToken cancellationToken = default)
    {
        var job = await talent.JobAsync(id, cancellationToken) ?? throw new NotFoundException(NotFound);
        if (await talent.HasApplicationsAsync(id, cancellationToken))
        {
            throw new BusinessRuleException(
                ErrorCodes.JobHasApplications, "People applied to this job, so it can only be closed. Their applications are kept for their time.");
        }

        talent.Remove(job);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    /// <summary>A job as the list shows it.</summary>
    public static JobPositionSummaryResponse Summary(
        JobPosition j, IReadOnlyList<ApplicationCount> counts, IReadOnlyDictionary<long, string> owners, DateOnly today)
    {
        var count = counts.FirstOrDefault(c => c.JobId == j.Id);
        return new JobPositionSummaryResponse(
            j.Id, j.Title, j.Slug, j.City, j.Country, j.Workplace, j.ContractType, j.Status, TalentRules.IsOpen(j.Status, j.ClosesOn, today),
            j.ClosesOn, j.OpenedAt, j.ClosedAt, j.OwnerId, j.OwnerId is { } owner ? owners.GetValueOrDefault(owner) : null,
            count?.All ?? 0, count?.New ?? 0);
    }

    private async Task FillAsync(JobPosition job, JobPositionRequest request, CancellationToken cancellationToken)
    {
        var title = request.Title.Trim();
        var description = request.Description.Trim();
        var requirements = request.Requirements.Select(r => (Text: r.Text.Trim(), r.MustHave)).ToList();
        TalentRules.CheckFair(title, requirements.Select(r => r.Text)).ThrowIfDenied();
        var country = directory.Country(request.Country.Trim())
            ?? throw new RequestValidationException(ErrorCodes.ValidationFailed, "country", "That country isn't in the list.");
        var ownerId = request.OwnerId ?? job.OwnerId ?? currentUser.Id;
        if (ownerId != job.OwnerId)
        {
            await CheckOwnerAsync(ownerId, cancellationToken);
        }

        if (TalentRules.IsOpen(job.Status, job.ClosesOn, clock.CompanyToday) && request.ClosesOn < clock.CompanyToday)
        {
            throw new RequestValidationException(ErrorCodes.ValidationFailed, "closesOn", "An open job's closing day can't be in the past. Close the job instead.");
        }

        var wordingChanged = job.Title != title || job.Description != description
            || !job.Requirements.OrderBy(r => r.Position).Select(r => (r.Text, r.MustHave)).SequenceEqual(requirements);

        // the page address follows the title until the job first opens, so links shared since keep working
        if (job.Status == JobPositionStatus.Draft && (job.Slug.Length == 0 || job.Title != title))
        {
            job.Slug = await SlugAsync(title, job.Id == 0 ? null : job.Id, cancellationToken);
        }

        job.Title = title;
        job.City = request.City.Trim();
        job.Country = country.Name;
        job.Workplace = request.Workplace;
        job.ContractType = request.ContractType;
        job.Description = description;
        job.PayMin = request.PayMin;
        job.PayMax = request.PayMax;
        job.PayCurrency = request.PayMin is null && request.PayMax is null ? null : request.PayCurrency;
        job.PayShown = request.PayShown;
        job.Portfolio = request.Portfolio;
        job.ClosesOn = request.ClosesOn;
        job.OwnerId = ownerId;
        SetRequirements(job, requirements);
        if (wordingChanged)
        {
            job.Revision++;
        }
    }

    /// <summary>The list in its new order, rows reused by place so no two ever share one.</summary>
    private static void SetRequirements(JobPosition job, IReadOnlyList<(string Text, bool MustHave)> requirements)
    {
        var rows = job.Requirements.OrderBy(r => r.Position).ToList();
        for (var i = 0; i < requirements.Count; i++)
        {
            var row = i < rows.Count ? rows[i] : new JobRequirement { Position = i + 1 };
            row.Text = requirements[i].Text;
            row.MustHave = requirements[i].MustHave;
            if (i >= rows.Count)
            {
                job.Requirements.Add(row);
            }
        }

        foreach (var surplus in rows.Skip(requirements.Count))
        {
            job.Requirements.Remove(surplus);
        }
    }

    private async Task CheckOwnerAsync(long ownerId, CancellationToken cancellationToken)
    {
        var found = (await talent.NamesAsync([ownerId], cancellationToken)).ContainsKey(ownerId);
        var access = found ? await permissions.GetAccessAsync(ownerId, cancellationToken) : null;
        if (access is null || !(access.Has(PermissionCodes.TalentView) || access.Has(PermissionCodes.TalentManage)))
        {
            throw new RequestValidationException(ErrorCodes.ValidationFailed, "ownerId", "The person hiring for the job must be someone who sees the Talent area.");
        }
    }

    private async Task<string> SlugAsync(string title, long? self, CancellationToken cancellationToken)
    {
        var start = WebsiteRules.SlugOf(title);
        var candidate = start;
        for (var n = 2; await talent.SlugTakenAsync(candidate, self, cancellationToken); n++)
        {
            var suffix = $"-{n}";
            candidate = start[..Math.Min(start.Length, WebsiteRules.MaxSlugLength - suffix.Length)].TrimEnd('-') + suffix;
        }

        return candidate;
    }

    private void Touch(JobPosition job)
    {
        job.UpdatedAt = clock.UtcNow;
        job.UpdatedById = currentUser.Id;
    }

    private async Task<JobPositionResponse> DescribeAsync(JobPosition job, CancellationToken cancellationToken)
    {
        var counts = await talent.CountsAsync(cancellationToken);
        var owners = job.OwnerId is { } owner ? await talent.NamesAsync([owner], cancellationToken) : new Dictionary<long, string>();
        return new JobPositionResponse(
            Summary(job, counts, owners, clock.CompanyToday),
            job.Description,
            job.PayMin,
            job.PayMax,
            job.PayCurrency,
            job.PayShown,
            job.Portfolio,
            job.Revision,
            job.Requirements.OrderBy(r => r.Position).Select(r => new JobRequirementResponse(r.Id, r.Text, r.MustHave)).ToList(),
            job.CreatedAt,
            job.UpdatedAt);
    }
}
