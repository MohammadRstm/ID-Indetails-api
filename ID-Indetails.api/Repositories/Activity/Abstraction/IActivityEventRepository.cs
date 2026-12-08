using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.Activity.Abstraction;

/// <summary>A project's progress as it was set: the new percentage and when.</summary>
public sealed record ProgressPoint(long ProjectId, DateTime At, decimal Percent);

/// <summary>Activity events are append-only: they are added, never updated or deleted.</summary>
public interface IActivityEventRepository
{
    /// <summary>Stages a new event; saved by the unit of work.</summary>
    void Add(ActivityEvent activityEvent);

    /// <summary>Every progress change of these projects before <paramref name="until"/>, oldest first. Not tracked.</summary>
    Task<IReadOnlyList<ProgressPoint>> ProgressAsync(IReadOnlyCollection<long> projectIds, DateTime until, CancellationToken cancellationToken = default);
}
