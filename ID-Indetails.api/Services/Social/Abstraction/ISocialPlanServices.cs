using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;

namespace ID_Indetails.api.Services.Social.Abstraction;

/// <summary>
/// "Plan with Proton" runs, as the Calendar starts, follows and stops them (docs/social-media.md, "Planning with
/// Proton"). Callers hold <c>social:publish</c> and <c>proton:use</c>; money shows only to <c>proton_budget:manage</c>.
/// </summary>
public interface ISocialPlanRunService
{
    Task<SocialPlanEstimateResponse> EstimateAsync(SocialPlanEstimateQuery query, CancellationToken cancellationToken = default);

    /// <summary>Queues a run for the worker. One run at a time for the whole company.</summary>
    Task<SocialPlanRunResponse> StartAsync(StartSocialPlanRunRequest request, CancellationToken cancellationToken = default);

    /// <summary>The latest run while it is queued or running, or for a while after it ended; null otherwise.</summary>
    Task<SocialPlanRunResponse?> CurrentAsync(CancellationToken cancellationToken = default);

    Task<SocialPlanRunResponse> GetAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Stops a run: the campaign being planned is cancelled, the rest skipped. A run that ended is returned as it is.</summary>
    Task<SocialPlanRunResponse> StopAsync(long id, CancellationToken cancellationToken = default);
}

/// <summary>The background side of the runs: what the planning worker does.</summary>
public interface ISocialPlanRunner
{
    /// <summary>Plans the oldest queued run, campaign by campaign. False when none was waiting.</summary>
    Task<bool> ProcessNextAsync(CancellationToken stoppingToken);

    /// <summary>After a restart: a run left running can't be carried on, so it ends failed. Returns how many.</summary>
    Task<int> EndInterruptedAsync(CancellationToken cancellationToken);
}
