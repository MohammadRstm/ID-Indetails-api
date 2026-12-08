using ID_Indetails.api.Constants;
using ID_Indetails.api.Data;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Activity.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.Activity.Implementation;

public sealed class ActivityEventRepository(IdIndetailsDbContext db) : IActivityEventRepository
{
    public void Add(ActivityEvent activityEvent) => db.ActivityEvents.Add(activityEvent);

    public async Task<IReadOnlyList<ProgressPoint>> ProgressAsync(
        IReadOnlyCollection<long> projectIds, DateTime until, CancellationToken cancellationToken = default)
        => await db.ActivityEvents.AsNoTracking()
            .Where(e => e.Kind == ActivityEventKinds.ProgressSet && e.ProjectId != null && projectIds.Contains(e.ProjectId.Value)
                && e.OccurredAt < until && e.Amount != null)
            .OrderBy(e => e.OccurredAt).ThenBy(e => e.Id)
            .Select(e => new ProgressPoint(e.ProjectId!.Value, e.OccurredAt, e.Amount!.Value))
            .ToListAsync(cancellationToken);
}
