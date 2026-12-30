using System.Text.Json;
using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Auth;
using ID_Indetails.api.Business.Execution;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Execution;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.Execution;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Activity.Abstraction;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Execution.Abstraction;
using ID_Indetails.api.Repositories.Projects.Abstraction;
using ID_Indetails.api.Services.Auth.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Execution.Abstraction;
using ID_Indetails.api.Services.Projects.Abstraction;

namespace ID_Indetails.api.Services.Execution.Implementation;

/// <summary>
/// A site's work items and how far along each is. Everyone who sees the site reads them. Its owner, and whoever holds
/// <c>site_progress:manage</c>, sets them up and corrects them while the site is open. The site's own progress follows
/// through <see cref="IProjectProgress"/>, so its history and every estimate made from it stay in one place.
/// </summary>
public sealed class SiteProgressService(
    ICurrentUser currentUser,
    IPermissionService permissions,
    IProjectRepository projects,
    IWorkItemRepository items,
    IWorkTypeRepository workTypes,
    IProjectProgress progress,
    ISiteProgressAlerts alerts,
    IActivityEventRepository activity,
    IUnitOfWork unitOfWork,
    IClock clock) : ISiteProgressService
{
    public async Task<SiteProgressResponse> GetAsync(long projectId, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(cancellationToken);
        return await DescribeAsync(actor, Site(actor, await projects.GetAsync(projectId, cancellationToken)), cancellationToken);
    }

    public async Task<SiteProgressHistoryResponse> HistoryAsync(long projectId, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(cancellationToken);
        var site = Site(actor, await projects.GetAsync(projectId, cancellationToken));

        var last = new Dictionary<long, int>();
        var reports = new List<WorkItemReportResponse>();
        foreach (var r in await items.ReportsAsync(site.Id, cancellationToken))
        {
            int? previous = last.TryGetValue(r.WorkItemId, out var before) ? before : null;
            reports.Add(new WorkItemReportResponse(r.WorkItemId, r.Kind, r.At, r.ProgressPct, previous, new PersonRefResponse(r.ById, r.ByName), r.Reason));
            last[r.WorkItemId] = r.ProgressPct;
        }

        var overall = await activity.ProgressAsync([site.Id], clock.UtcNow.AddMinutes(1), cancellationToken);
        return new SiteProgressHistoryResponse(reports, overall.Select(p => new ProgressPointResponse(p.At, (int)p.Percent)).ToList());
    }

    public async Task<SiteProgressResponse> SetItemsAsync(long projectId, SetSiteWorkItemsRequest request, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(cancellationToken);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var site = await OpenSiteForUpdateAsync(actor, projectId, cancellationToken);

        var siteDeadline = request.SiteDeadline!.Value;
        var planned = request.Items.Select(i => new WorkItemRules.Planned(i.WorkTypeId, i.StartsOn, i.Deadline!.Value, i.Weight)).ToList();
        WorkItemRules.CheckItems(planned, site.StartDate, siteDeadline).ThrowIfDenied();

        var types = (await workTypes.ListAsync(true, cancellationToken)).ToDictionary(t => t.Id);
        var existing = (await items.AllForUpdateAsync(site.Id, cancellationToken)).ToDictionary(i => i.WorkTypeId);
        for (var i = 0; i < planned.Count; i++)
        {
            var onSite = existing.TryGetValue(planned[i].WorkTypeId, out var item) && item.RemovedAt is null;
            var type = types.GetValueOrDefault(planned[i].WorkTypeId);
            WorkTypeRules.CheckPickable(type is not null, type?.ArchivedAt is not null, onSite, $"items[{i}].workTypeId").ThrowIfDenied();
            WorkItemRules.CheckStartingFigure(request.Items[i].ProgressPct is not null, onSite, i).ThrowIfDenied();
        }

        var now = clock.UtcNow;
        var kept = planned.Select(p => p.WorkTypeId).ToHashSet();
        var removed = existing.Values.Where(i => i.RemovedAt is null && !kept.Contains(i.WorkTypeId)).ToList();
        foreach (var item in removed)
        {
            item.RemovedAt = now;
        }

        var added = new List<string>();
        var weights = WorkItemRules.WeightsOf(planned);
        for (var i = 0; i < planned.Count; i++)
        {
            var (plan, start) = (planned[i], request.Items[i].ProgressPct);
            var isNew = !existing.TryGetValue(plan.WorkTypeId, out var item);
            if (isNew)
            {
                item = new ProjectWorkItem { ProjectId = site.Id, WorkTypeId = plan.WorkTypeId, CreatedAt = now, CreatedById = actor.UserId };
                items.Add(item);
            }

            if (isNew || item!.RemovedAt is not null)
            {
                added.Add(types[plan.WorkTypeId].Name);
                // without a figure nothing is said of it: a new one is at 0% until something is, one put back is where it was left
                if (start is { } figure)
                {
                    item!.ProgressPct = (byte)figure;
                    items.AddChange(new ProjectWorkItemChange
                    {
                        WorkItem = item,
                        ProgressPct = item.ProgressPct,
                        // a new item's counts from the morning, so work of that day logged afterwards comes after it
                        ChangedAt = isNew ? clock.CompanyDayStartUtc(clock.CompanyToday) : now,
                        ChangedById = actor.UserId,
                    });
                }
            }

            item!.RemovedAt = null;
            item.StartsOn = plan.StartsOn;
            item.Deadline = plan.Deadline;
            item.Weight = weights[i];
        }

        site.TargetDate = siteDeadline;
        site.UpdatedAt = now;
        activity.Add(Event(site, ActivityEventKinds.WorkItemsSet, actor.UserId, site.Id, "project",
            new { items = planned.Count, added, removed = removed.Select(i => i.WorkType.Name) }));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await progress.RefreshAsync(site, actor.UserId, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await DescribeAsync(actor, site, cancellationToken);
    }

    public async Task<SiteProgressResponse> CorrectAsync(
        long projectId, long itemId, CorrectWorkItemRequest request, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(cancellationToken);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var site = await OpenSiteForUpdateAsync(actor, projectId, cancellationToken);

        var item = (await items.AllForUpdateAsync(site.Id, cancellationToken)).SingleOrDefault(i => i.Id == itemId && i.RemovedAt is null)
            ?? throw new NotFoundException("That work type isn't on this site.");
        WorkItemRules.CheckCorrection(item.ProgressPct, request.ProgressPct).ThrowIfDenied();

        var (previous, reason) = (item.ProgressPct, request.Reason.Trim());
        item.ProgressPct = (byte)request.ProgressPct;
        items.AddChange(new ProjectWorkItemChange
        {
            WorkItem = item,
            ProgressPct = item.ProgressPct,
            Reason = reason,
            ChangedAt = clock.UtcNow,
            ChangedById = actor.UserId,
        });
        // the percentages sit in the payload: the amount columns are money's, hidden from whoever doesn't see it
        activity.Add(Event(site, ActivityEventKinds.WorkItemProgressSet, actor.UserId, item.Id, "work_item",
            new { name = item.WorkType.Name, progressPct = (int)item.ProgressPct, previousPct = (int)previous, reason }));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await progress.RefreshAsync(site, actor.UserId, cancellationToken);
        await alerts.LoweredAsync(site, item, previous, reason, actor.UserId, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await DescribeAsync(actor, site, cancellationToken);
    }

    private Task<UserAccess> ActorAsync(CancellationToken cancellationToken) => permissions.GetAccessAsync(currentUser.Id, cancellationToken);

    private static Project Site(UserAccess actor, Project? project)
    {
        if (project is null || !actor.CanSee(project.DomainCode))
        {
            throw new NotFoundException("Project not found.");
        }

        return project.DomainCode == DomainCodes.Execution
            ? project
            : throw new BusinessRuleException(ErrorCodes.NotForThisDomain, "Only Execution sites are measured by work type.");
    }

    private static bool Manages(UserAccess actor, Project site) => actor.Has(PermissionCodes.SiteProgressManage) || site.OwnerId == actor.UserId;

    /// <summary>The site, its row locked, for someone who may change its items now.</summary>
    private async Task<Project> OpenSiteForUpdateAsync(UserAccess actor, long projectId, CancellationToken cancellationToken)
    {
        var site = Site(actor, await projects.GetForUpdateAsync(projectId, cancellationToken));
        if (!Manages(actor, site))
        {
            throw new ForbiddenException(ErrorCodes.Forbidden, "Only the site's owner and the Execution admins set its work types and percentages.");
        }

        SiteRules.CheckOpen(site.DomainCode, site.Status, site.RevenueLockedAt is not null).ThrowIfDenied();
        return site;
    }

    private async Task<SiteProgressResponse> DescribeAsync(UserAccess actor, Project site, CancellationToken cancellationToken)
    {
        var today = clock.CompanyToday;
        var live = await items.LiveAsync(site.Id, cancellationToken);
        var reports = (await items.ReportsAsync(site.Id, cancellationToken)).ToLookup(r => r.WorkItemId);
        var manages = Manages(actor, site);

        return new SiteProgressResponse(
            site.Id,
            site.ProgressPct,
            live.Count > 0,
            live.Count > 0 && WorkItemRules.AreEqual(live.Select(i => i.Weight).ToList()),
            site.StartDate,
            site.TargetDate,
            site.TargetDate is { } deadline ? deadline.DayNumber - today.DayNumber : null,
            manages,
            manages && SiteRules.CheckOpen(site.DomainCode, site.Status, site.RevenueLockedAt is not null) is null,
            live.Select(i =>
            {
                var said = reports[i.Id].ToList();
                var start = SiteStanding.Of(i, said, clock).Start;
                return new SiteWorkItemResponse(
                    i.Id,
                    new WorkTypeRefResponse(i.WorkTypeId, i.WorkType.Name, i.WorkType.ArchivedAt is not null),
                    i.StartsOn,
                    start,
                    i.Deadline,
                    i.Weight,
                    i.ProgressPct,
                    WorkItemRules.PlannedPct(start, i.Deadline, today),
                    WorkItemRules.StateOf(i.ProgressPct, start, i.Deadline, today),
                    i.Deadline.DayNumber - today.DayNumber,
                    said.LastOrDefault() is { } last ? new WorkItemLastReportResponse(last.At, new PersonRefResponse(last.ById, last.ByName), last.Kind) : null);
            }).ToList(),
            SiteStanding.WarningsOf(site, live, reports, clock));
    }

    private ActivityEvent Event(Project site, string kind, long actorId, long subjectId, string subjectType, object payload) => new()
    {
        DomainCode = site.DomainCode,
        Kind = kind,
        OccurredAt = clock.UtcNow,
        ActorId = actorId,
        ProjectId = site.Id,
        SubjectType = subjectType,
        SubjectId = subjectId,
        Payload = JsonSerializer.Serialize(payload),
    };
}
