using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.Social.Abstraction;

/// <summary>A Higgsfield job with the names it is shown with.</summary>
public sealed record SocialGenerationRow(SocialGeneration Generation, string SourceName, string? SecondName, string? RequesterName);

/// <summary>What a library item was made from: the job that made it and the picture it started from.</summary>
/// <param name="SourceThumbKey">The source's thumbnail, while it is in the library.</param>
public sealed record SocialGenerationOrigin(
    long GenerationId, Enums.SocialGenerationKind Kind, string Preset, long SourceAssetId, string SourceName, string? SourceThumbKey, bool ByProton);

/// <summary>The Higgsfield jobs of the Social media area (docs/social-media.md, "Made with Higgsfield").</summary>
public interface ISocialGenerationRepository
{
    void Add(SocialGeneration generation);

    /// <summary>A job, tracked, to change it.</summary>
    Task<SocialGeneration?> GetAsync(long id, CancellationToken cancellationToken = default);

    Task<SocialGenerationRow?> GetRowAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>The newest jobs first.</summary>
    Task<IReadOnlyList<SocialGenerationRow>> ListAsync(int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// What the jobs asked for since <paramref name="since"/> take of the month: what was charged for those that ended,
    /// and the estimate of those still queued or being made.
    /// </summary>
    Task<decimal> UsedSinceAsync(DateTime since, CancellationToken cancellationToken = default);

    /// <summary>What a "Plan with Proton" run's jobs took: charged for those that ended, estimated for those still open.</summary>
    Task<decimal> UsedByPlanRunAsync(long runId, CancellationToken cancellationToken = default);

    /// <summary>A run's jobs asked for since <paramref name="since"/>, oldest first, untracked.</summary>
    Task<IReadOnlyList<SocialGeneration>> OfPlanRunAsync(long runId, DateTime since, CancellationToken cancellationToken = default);

    /// <summary>The oldest job waiting to be sent, tracked.</summary>
    Task<SocialGeneration?> NextQueuedAsync(CancellationToken cancellationToken = default);

    /// <summary>The jobs Higgsfield is making, tracked, oldest first.</summary>
    Task<IReadOnlyList<SocialGeneration>> RunningAsync(CancellationToken cancellationToken = default);

    /// <summary>Whether any job is waiting to be sent or being made.</summary>
    Task<bool> AnyOpenAsync(CancellationToken cancellationToken = default);

    /// <summary>What each of these jobs made its item from, by job id.</summary>
    Task<IReadOnlyDictionary<long, SocialGenerationOrigin>> OriginsAsync(IReadOnlyCollection<long> generationIds, CancellationToken cancellationToken = default);
}
