using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Execution.Abstraction;
using ID_Indetails.api.Repositories.Projects.Abstraction;
using ID_Indetails.api.Services.Execution.Abstraction;
using ID_Indetails.api.Services.Projects.Abstraction;

namespace ID_Indetails.api.Services.Execution.Implementation;

public sealed class WorkItemProgress(
    IProjectRepository projects,
    IWorkItemRepository items,
    IProjectProgress progress,
    IUnitOfWork unitOfWork) : IWorkItemProgress
{
    public Task<IReadOnlyList<long>> SitesOfAsync(
        IReadOnlyCollection<long> projectIds, IReadOnlyCollection<long> entryIds, CancellationToken cancellationToken = default)
        => items.SitesOfAsync(projectIds, entryIds, cancellationToken);

    public async Task LockSitesAsync(IReadOnlyList<long> siteIds, CancellationToken cancellationToken = default)
    {
        foreach (var id in siteIds)
        {
            await projects.GetForUpdateAsync(id, cancellationToken);
        }
    }

    public async Task RefreshAsync(IEnumerable<long?> itemIds, long actorId, CancellationToken cancellationToken = default)
    {
        var ids = itemIds.OfType<long>().Distinct().ToList();
        if (ids.Count == 0)
        {
            return;
        }

        var latest = (await items.ReportsOfAsync(ids, cancellationToken))
            .GroupBy(r => r.WorkItemId)
            .ToDictionary(g => g.Key, g => g.Last().ProgressPct);
        var touched = await items.ForUpdateAsync(ids, cancellationToken);
        foreach (var item in touched)
        {
            item.ProgressPct = latest.GetValueOrDefault(item.Id);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        foreach (var siteId in touched.Select(i => i.ProjectId).Distinct().Order())
        {
            await progress.RefreshAsync((await projects.GetForUpdateAsync(siteId, cancellationToken))!, actorId, cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
