using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.Social.Abstraction;

/// <summary>
/// "Plan with Proton" runs. A run and its campaigns change state with single conditional updates, so the person
/// stopping a run and the worker planning it can't overwrite each other.
/// </summary>
public interface ISocialPlanRunRepository
{
    /// <summary>Staged; saved with the unit of work.</summary>
    void Add(SocialPlanRun run);

    /// <summary>With its campaigns in their order. Not tracked.</summary>
    Task<SocialPlanRun?> GetAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>The run started last, with its campaigns. Not tracked.</summary>
    Task<SocialPlanRun?> LatestAsync(CancellationToken cancellationToken = default);

    /// <summary>Whether a run is queued or running.</summary>
    Task<bool> AnyGoingOnAsync(CancellationToken cancellationToken = default);

    /// <summary>The oldest queued run.</summary>
    Task<long?> NextQueuedAsync(CancellationToken cancellationToken = default);

    /// <summary>The runs left running, for after a restart.</summary>
    Task<IReadOnlyList<long>> RunningAsync(CancellationToken cancellationToken = default);

    Task<SocialPlanRunStatus?> StatusAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Campaigns' names, removed ones included: a run keeps naming what it planned.</summary>
    Task<IReadOnlyDictionary<long, string>> CampaignNamesAsync(IReadOnlyCollection<long> campaignIds, CancellationToken cancellationToken = default);

    /// <summary>The cost of the latest finished campaigns that cost something, newest first.</summary>
    Task<IReadOnlyList<decimal>> RecentCampaignCostsAsync(int take, CancellationToken cancellationToken = default);

    /// <summary>Queued to running. False when it was no longer queued.</summary>
    Task<bool> StartRunAsync(long id, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>Queued to stopped and finished, before the worker took it. False when it was no longer queued.</summary>
    Task<bool> StopQueuedAsync(long id, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>Running to stopped; the worker finishes it. False when it wasn't running.</summary>
    Task<bool> StopRunningAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Running to <paramref name="status"/>. False when it wasn't running (someone stopped it).</summary>
    Task<bool> EndRunAsync(long id, SocialPlanRunStatus status, CancellationToken cancellationToken = default);

    /// <summary>Records when a run that ended finished, once.</summary>
    Task MarkFinishedAsync(long id, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>One campaign, queued to running. False when it was no longer queued (the run was stopped).</summary>
    Task<bool> StartCampaignAsync(long rowId, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>Records how one campaign ended, and adds its cost to its run's.</summary>
    Task FinishCampaignAsync(
        long runId, long rowId, SocialPlanCampaignStatus status, int postsScheduled, decimal costUsd, string? error, string? summary, DateTime now,
        CancellationToken cancellationToken = default);

    /// <summary>Every campaign of the run still in <paramref name="from"/> to <paramref name="to"/>, with why.</summary>
    Task EndCampaignsAsync(long runId, SocialPlanCampaignStatus from, SocialPlanCampaignStatus to, string? error, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>
    /// The posts of a campaign that Proton scheduled for <paramref name="userId"/> between the two instants: made by
    /// Proton, by them, given a time, and not removed.
    /// </summary>
    Task<int> PostsScheduledAsync(long campaignId, long userId, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);
}
