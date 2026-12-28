using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Execution;
using ID_Indetails.api.DTO.Response.Execution;
using ID_Indetails.api.Services.Execution.Abstraction;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// An Execution site's progress by work type. Everyone who sees the site reads it. <c>project:view</c> on the changes is
/// for the site's owner, who makes them on their own site: the service decides.
/// </summary>
[ApiController]
[Route("api/projects/{projectId:long}/work-items")]
public sealed class SiteProgressController(ISiteProgressService progress) : ControllerBase
{
    /// <summary>The site's work items with their dates, weights and percentages, and where each stands today.</summary>
    [HttpGet]
    [HasPermission(PermissionCodes.ProjectView)]
    public Task<SiteProgressResponse> Get(long projectId, CancellationToken cancellationToken)
        => progress.GetAsync(projectId, cancellationToken);

    /// <summary>Every percentage said for the site's items, with who and why, and how the whole site moved.</summary>
    [HttpGet("history")]
    [HasPermission(PermissionCodes.ProjectView)]
    public Task<SiteProgressHistoryResponse> History(long projectId, CancellationToken cancellationToken)
        => progress.HistoryAsync(projectId, cancellationToken);

    /// <summary>Sets the site's items, all of them, with the site's own deadline. Its progress comes from them from then on.</summary>
    [HttpPut]
    [HasAnyPermission(PermissionCodes.SiteProgressManage, PermissionCodes.ProjectView)]
    public Task<SiteProgressResponse> SetItems(long projectId, SetSiteWorkItemsRequest request, CancellationToken cancellationToken)
        => progress.SetItemsAsync(projectId, request, cancellationToken);

    /// <summary>Corrects how far along one item is, with the reason.</summary>
    [HttpPost("{itemId:long}/progress")]
    [HasAnyPermission(PermissionCodes.SiteProgressManage, PermissionCodes.ProjectView)]
    public Task<SiteProgressResponse> Correct(long projectId, long itemId, CorrectWorkItemRequest request, CancellationToken cancellationToken)
        => progress.CorrectAsync(projectId, itemId, request, cancellationToken);
}
