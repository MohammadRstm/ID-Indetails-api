using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.WorkEntries;
using ID_Indetails.api.DTO.Response.WorkEntries;
using ID_Indetails.api.Services.WorkEntries.Abstraction;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>Everyone's work by project and by person. Money only for callers with financial:view.</summary>
[ApiController]
[Route("api")]
public sealed class WorkInsightsController(IWorkInsightsService workInsightsService) : ControllerBase
{
    /// <summary>
    /// A project's logged work: totals, activity level, weekly hours, when work happens and its contributors. An
    /// Execution site's needs <c>site_hours:view</c>, a Design project's <c>work_entry:view_all</c>.
    /// </summary>
    [HttpGet("projects/{projectId:long}/work")]
    [HasAnyPermission(PermissionCodes.WorkEntryViewAll, PermissionCodes.SiteHoursView)]
    public Task<ProjectWorkResponse> ProjectWork(long projectId, [FromQuery] ProjectWorkQuery query, CancellationToken cancellationToken)
        => workInsightsService.ProjectWorkAsync(projectId, query, cancellationToken);

    /// <summary>One person's work on a project, narrowed like the contributors table.</summary>
    [HttpGet("projects/{projectId:long}/work/people/{userId:long}")]
    [HasAnyPermission(PermissionCodes.WorkEntryViewAll, PermissionCodes.SiteHoursView)]
    public Task<ProjectContributorDetailResponse> Contributor(
        long projectId,
        long userId,
        [FromQuery] ProjectWorkQuery query,
        CancellationToken cancellationToken)
        => workInsightsService.ContributorAsync(projectId, userId, query, cancellationToken);

    /// <summary>A Design project's history day by day, with its status changes, progress and quiet gaps.</summary>
    [HttpGet("projects/{projectId:long}/timeline")]
    [HasPermission(PermissionCodes.WorkEntryViewAll)]
    public Task<ProjectTimelineResponse> Timeline(long projectId, CancellationToken cancellationToken)
        => workInsightsService.TimelineAsync(projectId, cancellationToken);

    /// <summary>Everyone of the Design domain with their hours, most this week first.</summary>
    /// <summary>The entries of a day, week, month or year (at most 366 days), for the Timeline tab's lanes and one-day view.</summary>
    [HttpGet("projects/{projectId:long}/timeline/entries")]
    [HasPermission(PermissionCodes.WorkEntryViewAll)]
    public Task<IReadOnlyList<TimelineEntryResponse>> TimelineEntries(
        long projectId,
        [FromQuery] TimelineEntriesQuery query,
        CancellationToken cancellationToken)
        => workInsightsService.TimelineEntriesAsync(projectId, query, cancellationToken);

    /// <summary>Cost and payments week by week: the payment-vs-cost and weekly labour charts, and the project report.</summary>
    [HttpGet("projects/{projectId:long}/cost-timeline")]
    [HasPermission(PermissionCodes.FinancialView)]
    public Task<ProjectCostTimelineResponse> CostTimeline(long projectId, CancellationToken cancellationToken)
        => workInsightsService.CostTimelineAsync(projectId, cancellationToken);

    [HttpGet("work/people")]
    [HasPermission(PermissionCodes.WorkEntryViewAll)]
    public Task<IReadOnlyList<PersonWorkResponse>> People([FromQuery] PeopleWorkQuery query, CancellationToken cancellationToken)
        => workInsightsService.PeopleAsync(query, cancellationToken);
}
