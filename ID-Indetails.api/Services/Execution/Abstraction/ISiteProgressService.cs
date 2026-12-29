using ID_Indetails.api.DTO.Request.Execution;
using ID_Indetails.api.DTO.Response.Execution;

namespace ID_Indetails.api.Services.Execution.Abstraction;

/// <summary>An Execution site's progress by work type (<see cref="Business.Execution.WorkItemRules"/>).</summary>
public interface ISiteProgressService
{
    Task<SiteProgressResponse> GetAsync(long projectId, CancellationToken cancellationToken = default);

    Task<SiteProgressHistoryResponse> HistoryAsync(long projectId, CancellationToken cancellationToken = default);

    /// <summary>Sets the site's items, all of them, with its deadline: the site's progress comes from them from then on.</summary>
    Task<SiteProgressResponse> SetItemsAsync(long projectId, SetSiteWorkItemsRequest request, CancellationToken cancellationToken = default);

    Task<SiteProgressResponse> CorrectAsync(long projectId, long itemId, CorrectWorkItemRequest request, CancellationToken cancellationToken = default);
}
