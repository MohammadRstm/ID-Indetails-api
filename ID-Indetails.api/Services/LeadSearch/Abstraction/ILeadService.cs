using ID_Indetails.api.DTO.Request.LeadSearch;
using ID_Indetails.api.DTO.Response.LeadSearch;

namespace ID_Indetails.api.Services.LeadSearch.Abstraction;

/// <summary>The leads Lead Search found, what the company decides about them, and the deeper look (docs/lead-search.md).</summary>
public interface ILeadService
{
    Task<LeadsResponse> ListAsync(LeadsQuery query, CancellationToken cancellationToken = default);

    Task<LeadResponse> GetAsync(long id, CancellationToken cancellationToken = default);

    Task<LeadResponse> UpdateAsync(long id, UpdateLeadRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Queues a deeper look at the lead. Refused on a private person's request, on a lead that matches a client (checked
    /// against today's clients), while another run is queued or running, and when its estimate passes a cap.
    /// </summary>
    Task<LeadSearchRunResponse> StartDeeperLookAsync(long id, CancellationToken cancellationToken = default);
}
