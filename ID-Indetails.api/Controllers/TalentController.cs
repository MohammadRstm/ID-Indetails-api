using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Talent;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Talent;
using ID_Indetails.api.DTO.Response.Talent;
using ID_Indetails.api.RateLimiting;
using ID_Indetails.api.Services.Talent.Abstraction;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// The Talent area: the company's job openings and the people who apply (docs/talent.md). Reading needs
/// <c>talent:view</c> or <c>talent:manage</c>; changing needs <c>talent:manage</c>. Applications arrive through the
/// website's careers page (<c>POST /api/public/website/careers/applications</c>) or are added here by hand.
/// </summary>
[ApiController]
[Route("api/talent")]
public sealed class TalentController(ITalentJobService jobs, ITalentApplicationService applications) : ControllerBase
{
    /// <summary>Room for the multipart envelope around the largest CV.</summary>
    private const long EnvelopeBytes = 1024 * 1024;

    /// <summary>Every job, newest first, with how many applied, and the general pool's counts.</summary>
    [HttpGet("jobs")]
    [HasAnyPermission(PermissionCodes.TalentView, PermissionCodes.TalentManage)]
    public Task<JobPositionsResponse> Jobs(CancellationToken cancellationToken) => jobs.ListAsync(cancellationToken);

    [HttpGet("jobs/{id:long}")]
    [HasAnyPermission(PermissionCodes.TalentView, PermissionCodes.TalentManage)]
    public Task<JobPositionResponse> Job(long id, CancellationToken cancellationToken) => jobs.GetAsync(id, cancellationToken);

    /// <summary>A new job, as a draft: nobody sees it until it is opened.</summary>
    [HttpPost("jobs")]
    [HasPermission(PermissionCodes.TalentManage)]
    public async Task<ActionResult<JobPositionResponse>> CreateJob(JobPositionRequest request, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await jobs.CreateAsync(request, cancellationToken));

    [HttpPut("jobs/{id:long}")]
    [HasPermission(PermissionCodes.TalentManage)]
    public Task<JobPositionResponse> UpdateJob(long id, JobPositionRequest request, CancellationToken cancellationToken)
        => jobs.UpdateAsync(id, request, cancellationToken);

    /// <summary>Puts the job on the careers page. It needs a must-have requirement and a closing day still ahead.</summary>
    [HttpPost("jobs/{id:long}/open")]
    [HasPermission(PermissionCodes.TalentManage)]
    public Task<JobPositionResponse> OpenJob(long id, CancellationToken cancellationToken) => jobs.OpenAsync(id, cancellationToken);

    /// <summary>Takes the job off the careers page; its applications stay.</summary>
    [HttpPost("jobs/{id:long}/close")]
    [HasPermission(PermissionCodes.TalentManage)]
    public Task<JobPositionResponse> CloseJob(long id, CancellationToken cancellationToken) => jobs.CloseAsync(id, cancellationToken);

    /// <summary>Only a job nobody applied to.</summary>
    [HttpDelete("jobs/{id:long}")]
    [HasPermission(PermissionCodes.TalentManage)]
    public async Task<IActionResult> DeleteJob(long id, CancellationToken cancellationToken)
    {
        await jobs.DeleteAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>One job's applications (<c>?jobId=</c>), or the general pool's without one, newest first; <c>?status=</c> narrows them.</summary>
    [HttpGet("applications")]
    [HasAnyPermission(PermissionCodes.TalentView, PermissionCodes.TalentManage)]
    public Task<JobApplicationsResponse> Applications([FromQuery] JobApplicationsQuery query, CancellationToken cancellationToken)
        => applications.ListAsync(query, cancellationToken);

    [HttpGet("applications/{id:long}")]
    [HasAnyPermission(PermissionCodes.TalentView, PermissionCodes.TalentManage)]
    public Task<JobApplicationResponse> Application(long id, CancellationToken cancellationToken) => applications.GetAsync(id, cancellationToken);

    /// <summary>Moves the application on. With <c>tellApplicant</c> and "not selected", the applicant is emailed, once.</summary>
    [HttpPut("applications/{id:long}/status")]
    [HasPermission(PermissionCodes.TalentManage)]
    public Task<JobApplicationResponse> SetStatus(long id, ApplicationStatusRequest request, CancellationToken cancellationToken)
        => applications.SetStatusAsync(id, request, cancellationToken);

    [HttpPut("applications/{id:long}/note")]
    [HasPermission(PermissionCodes.TalentManage)]
    public Task<JobApplicationResponse> SetNote(long id, ApplicationNoteRequest request, CancellationToken cancellationToken)
        => applications.SetNoteAsync(id, request, cancellationToken);

    /// <summary>Someone added by hand, with their CV (multipart/form-data, the file in <c>cv</c>), to a job or the general pool.</summary>
    [HttpPost("applications")]
    [HasPermission(PermissionCodes.TalentManage)]
    [EnableRateLimiting(RateLimitPolicies.Upload)]
    [RequestSizeLimit(TalentRules.MaxCvBytes + EnvelopeBytes)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<JobApplicationResponse>> AddApplication([FromForm] StaffApplicationForm form, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await applications.AddAsync(form, cancellationToken));

    /// <summary>Puts the applicant forward for another job, with a copy of the same CV.</summary>
    [HttpPost("applications/{id:long}/consider")]
    [HasPermission(PermissionCodes.TalentManage)]
    public async Task<ActionResult<JobApplicationResponse>> Consider(long id, ConsiderApplicationRequest request, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await applications.ConsiderAsync(id, request, cancellationToken));

    /// <summary>A five-minute link to the CV: a PDF or picture opens, a Word file downloads.</summary>
    [HttpGet("applications/{id:long}/cv")]
    [HasAnyPermission(PermissionCodes.TalentView, PermissionCodes.TalentManage)]
    public Task<CvLinkResponse> Cv(long id, CancellationToken cancellationToken) => applications.CvLinkAsync(id, cancellationToken);

    /// <summary>Deletes the person, every application and every CV of theirs, for good: when they ask, or by mistake.</summary>
    [HttpDelete("applicants/{applicantId:long}")]
    [HasPermission(PermissionCodes.TalentManage)]
    public async Task<IActionResult> DeleteApplicant(long applicantId, CancellationToken cancellationToken)
    {
        await applications.DeleteApplicantAsync(applicantId, cancellationToken);
        return NoContent();
    }
}
