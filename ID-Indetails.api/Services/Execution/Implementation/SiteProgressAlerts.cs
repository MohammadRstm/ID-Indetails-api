using System.Text.Json;
using ID_Indetails.api.Business.Execution;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Execution.Abstraction;
using ID_Indetails.api.Repositories.Projects.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Execution.Abstraction;
using ID_Indetails.api.Services.Notifications.Abstraction;

namespace ID_Indetails.api.Services.Execution.Implementation;

public sealed class SiteProgressAlerts(
    IProjectRepository projects,
    IWorkItemRepository items,
    INotificationSender sender,
    IClock clock) : ISiteProgressAlerts
{
    /// <summary>Deadlines that passed longer ago aren't sent, so turning this on doesn't flood anyone. The site's page shows them.</summary>
    public const int PassedLookbackDays = 7;

    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        var sites = await projects.MatchingAsync(
            new ProjectSearch([DomainCodes.Execution], null, ProjectStatus.Active, null, null, DomainCodes.Execution, 1, int.MaxValue), cancellationToken);
        if (sites.Count == 0)
        {
            return;
        }

        var live = await items.LiveAsync(sites.Select(s => s.Id).ToList(), cancellationToken);
        var said = (await items.ReportsOfAsync(live.Select(i => i.Id).ToList(), cancellationToken)).ToLookup(r => r.WorkItemId);
        var itemsOf = live.ToLookup(i => i.ProjectId);
        var leads = await LeadsAsync(cancellationToken);
        foreach (var site in sites)
        {
            foreach (var warning in SiteStanding.WarningsOf(site, itemsOf[site.Id].ToList(), said, clock)
                         .Where(w => w.Kind != SiteWarningKind.DeadlinePassed || w.Days <= PassedLookbackDays))
            {
                await sender.SendOnceAsync(
                    new NotificationDraft(NotificationKinds.SiteProgressWarning, null, site.DomainCode, site.Id, "project", site.Id,
                        new
                        {
                            projectTitle = site.Title,
                            warning = JsonNamingPolicy.SnakeCaseLower.ConvertName(warning.Kind.ToString()),
                            workType = warning.WorkType,
                            day = warning.Day,
                            days = warning.Days,
                            progressPct = warning.ProgressPct,
                            plannedPct = warning.PlannedPct,
                        }),
                    SiteWarningRules.KeyOf(site.Id, warning.Kind, warning.WorkItemId, warning.Day),
                    leads.Append(site.OwnerId),
                    cancellationToken);
            }
        }
    }

    public async Task LoweredAsync(
        Project site, ProjectWorkItem item, byte previousPct, string? reason, long actorId, CancellationToken cancellationToken = default)
    {
        // an item taken off the site, or a site that is done, no longer needs anyone's attention
        if (item.ProgressPct >= previousPct || item.RemovedAt is not null || site.Status is ProjectStatus.Completed or ProjectStatus.Archived)
        {
            return;
        }

        await sender.SendAsync(
            new NotificationDraft(NotificationKinds.SiteProgressDropped, actorId, site.DomainCode, site.Id, "project", site.Id,
                new
                {
                    projectTitle = site.Title,
                    workType = item.WorkType.Name,
                    progressPct = (int)item.ProgressPct,
                    previousPct = (int)previousPct,
                    reason,
                }),
            (await LeadsAsync(cancellationToken)).Append(site.OwnerId),
            cancellationToken);
    }

    private Task<IReadOnlyList<long>> LeadsAsync(CancellationToken cancellationToken)
        => sender.HoldersAsync(DomainCodes.Execution, PermissionCodes.SiteProgressManage, cancellationToken);
}
