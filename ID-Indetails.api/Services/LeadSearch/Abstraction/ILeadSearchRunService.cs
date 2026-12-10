using ID_Indetails.api.DTO.Request.LeadSearch;
using ID_Indetails.api.DTO.Response.LeadSearch;

namespace ID_Indetails.api.Services.LeadSearch.Abstraction;

/// <summary>Lead Search's searches: the estimate, starting and cancelling one, and what each spent (docs/lead-search.md).</summary>
public interface ILeadSearchRunService
{
    Task<LeadSearchRunsResponse> ListAsync(LeadSearchRunsQuery query, CancellationToken cancellationToken = default);

    Task<LeadSearchRunDetailResponse> GetAsync(long id, CancellationToken cancellationToken = default);

    Task<LeadSearchEstimateResponse> EstimateAsync(CancellationToken cancellationToken = default);

    /// <summary>Queues a search over the active objectives, if its estimate fits under both caps and nothing else runs.</summary>
    Task<LeadSearchRunResponse> StartAsync(CancellationToken cancellationToken = default);

    /// <summary>Cancels a queued run at once, or asks a running one to stop at its next step, keeping what it found.</summary>
    Task<LeadSearchRunResponse> CancelAsync(long id, CancellationToken cancellationToken = default);
}
