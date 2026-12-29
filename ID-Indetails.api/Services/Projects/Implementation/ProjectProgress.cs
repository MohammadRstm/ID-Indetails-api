using ID_Indetails.api.Business.Execution;
using ID_Indetails.api.Business.Projects;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Activity.Abstraction;
using ID_Indetails.api.Repositories.Execution.Abstraction;
using ID_Indetails.api.Repositories.Requirements.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Projects.Abstraction;

namespace ID_Indetails.api.Services.Projects.Implementation;

public sealed class ProjectProgress(
    IRequirementRepository requirements,
    IWorkItemRepository workItems,
    IActivityEventRepository activity,
    IProjectNotifier notifier,
    IClock clock) : IProjectProgress
{
    public Task RefreshAsync(Project project, long actorId, CancellationToken cancellationToken = default)
        => RefreshReopenedAsync(project, actorId, null, cancellationToken);

    public async Task RefreshReopenedAsync(Project project, long actorId, DateTime? closedAt, CancellationToken cancellationToken = default)
    {
        if (project.DomainCode == DomainCodes.Execution)
        {
            // a site's was set by hand before it was measured by work type
            project.ProgressSetAt = null;
            project.ProgressSetById = null;
            await ChangeAsync(project, await SiteProgressAsync(project, closedAt, cancellationToken), actorId, cancellationToken);
            return;
        }

        // a percentage set by hand stays until someone puts it back to automatic
        if (project.ProgressSetAt is not null)
        {
            return;
        }

        var (total, done) = await requirements.CountAsync(project.Id, cancellationToken);
        await ChangeAsync(project, ProgressCalculator.Percent(total, done, project.Status), actorId, cancellationToken);
    }

    /// <summary>A closed site is done; an open one is as far as its items are, or, with none yet, where it was.</summary>
    private async Task<byte> SiteProgressAsync(Project site, DateTime? closedAt, CancellationToken cancellationToken)
    {
        if (site.Status is ProjectStatus.Completed or ProjectStatus.Archived)
        {
            return 100;
        }

        var items = await workItems.LiveAsync(site.Id, cancellationToken);
        if (items.Count > 0)
        {
            return WorkItemRules.Overall(items.Select(i => (i.Weight, i.ProgressPct)).ToList());
        }

        return closedAt is { } closed
            ? (byte)((await activity.ProgressAsync([site.Id], closed, cancellationToken)).LastOrDefault()?.Percent ?? 0)
            : site.ProgressPct;
    }

    public async Task SetAsync(Project project, byte? percent, long actorId, CancellationToken cancellationToken = default)
    {
        if (percent is null)
        {
            project.ProgressSetAt = null;
            project.ProgressSetById = null;
            await RefreshAsync(project, actorId, cancellationToken);
            return;
        }

        project.ProgressSetAt = clock.UtcNow;
        project.ProgressSetById = actorId;
        await ChangeAsync(project, percent.Value, actorId, cancellationToken);
    }

    private async Task ChangeAsync(Project project, byte next, long actorId, CancellationToken cancellationToken)
    {
        if (next == project.ProgressPct)
        {
            return;
        }

        activity.Add(new ActivityEvent
        {
            DomainCode = project.DomainCode,
            Kind = ActivityEventKinds.ProgressSet,
            OccurredAt = clock.UtcNow,
            ActorId = actorId,
            ProjectId = project.Id,
            SubjectType = "project",
            SubjectId = project.Id,
            Amount = next,
            PrevAmount = project.ProgressPct,
        });
        var previous = project.ProgressPct;
        project.ProgressPct = next;
        await notifier.ProgressChangedAsync(project, previous, actorId, cancellationToken);
    }
}
