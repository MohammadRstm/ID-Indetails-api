using ID_Indetails.api.DTO.Request.LeadSearch;
using ID_Indetails.api.DTO.Response.LeadSearch;

namespace ID_Indetails.api.Services.LeadSearch.Abstraction;

/// <summary>Lead Search's setup: the profile every search is given, and the objectives (docs/lead-search.md, "Setup").</summary>
public interface ILeadSearchSetupService
{
    Task<LeadSearchSettingsResponse> GetSettingsAsync(CancellationToken cancellationToken = default);

    Task<LeadSearchSettingsResponse> UpdateSettingsAsync(UpdateLeadSearchSettingsRequest request, CancellationToken cancellationToken = default);

    Task<LeadObjectivesResponse> ListObjectivesAsync(CancellationToken cancellationToken = default);

    Task<LeadObjectiveResponse> CreateObjectiveAsync(LeadObjectiveRequest request, CancellationToken cancellationToken = default);

    Task<LeadObjectiveResponse> UpdateObjectiveAsync(long id, LeadObjectiveRequest request, CancellationToken cancellationToken = default);

    /// <summary>Discards a draft that was never switched on; any other objective is switched off instead.</summary>
    Task DeleteObjectiveAsync(long id, CancellationToken cancellationToken = default);

    Task<LeadObjectiveDraftEstimateResponse> DraftEstimateAsync(CancellationToken cancellationToken = default);

    /// <summary>Queues a drafting run (docs/lead-search.md, "Drafting objectives").</summary>
    Task<LeadSearchRunResponse> DraftObjectivesAsync(DraftLeadObjectivesRequest request, CancellationToken cancellationToken = default);
}
