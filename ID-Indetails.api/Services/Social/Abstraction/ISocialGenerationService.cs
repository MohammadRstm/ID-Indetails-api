using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;

namespace ID_Indetails.api.Services.Social.Abstraction;

/// <summary>Making videos and pictures from library pictures with Higgsfield (docs/social-media.md, "Made with Higgsfield").</summary>
public interface ISocialGenerationService
{
    /// <summary>What making it would cost, and whether it fits the month's cap.</summary>
    Task<SocialGenerationEstimateResponse> EstimateAsync(SocialGenerationEstimateQuery query, CancellationToken cancellationToken = default);

    /// <summary>
    /// Queues a job for the worker. Refused with <c>422 social_generation_cap_exceeded</c> when it would take the month
    /// past its cap, and with <c>503 social_generation_unavailable</c> while Higgsfield isn't set up.
    /// </summary>
    Task<SocialGenerationResponse> CreateAsync(CreateSocialGenerationRequest request, CancellationToken cancellationToken = default);

    /// <summary>The same, marked as asked for through Proton when <paramref name="byProton"/>.</summary>
    Task<SocialGenerationResponse> CreateAsync(CreateSocialGenerationRequest request, bool byProton, CancellationToken cancellationToken = default);

    Task<SocialGenerationsResponse> ListAsync(CancellationToken cancellationToken = default);

    Task<SocialGenerationResponse> GetAsync(long id, CancellationToken cancellationToken = default);
}

/// <summary>The worker's side: sends what was asked for to Higgsfield and brings back what it made.</summary>
public interface ISocialGenerationRunner
{
    /// <summary>
    /// One step: finishes a job Higgsfield has ended, or sends the oldest one waiting. True when it did something, so the
    /// worker asks again at once.
    /// </summary>
    Task<bool> ProcessNextAsync(CancellationToken cancellationToken = default);

    /// <summary>Whether any job is waiting or being made: the worker then looks again in a few seconds.</summary>
    Task<bool> AnyOpenAsync(CancellationToken cancellationToken = default);
}
