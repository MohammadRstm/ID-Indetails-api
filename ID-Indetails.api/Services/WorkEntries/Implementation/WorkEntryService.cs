using System.Text.Json;
using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Auth;
using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Business.Company;
using ID_Indetails.api.Business.Execution;
using ID_Indetails.api.Business.Projects;
using ID_Indetails.api.Business.TimeOff;
using ID_Indetails.api.Business.WorkEntries;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.WorkEntries;
using ID_Indetails.api.DTO.Response.WorkEntries;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Activity.Abstraction;
using ID_Indetails.api.Repositories.Auth.Abstraction;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Execution.Abstraction;
using ID_Indetails.api.Repositories.Projects.Abstraction;
using ID_Indetails.api.Repositories.WorkEntries.Abstraction;
using ID_Indetails.api.Services.Auth.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Company.Abstraction;
using ID_Indetails.api.Services.Execution.Abstraction;
using ID_Indetails.api.Services.Files.Abstraction;
using ID_Indetails.api.Services.Payroll.Abstraction;
using ID_Indetails.api.Services.Projects.Abstraction;
using ID_Indetails.api.Services.Projects.Implementation;
using ID_Indetails.api.Services.Settings.Abstraction;
using ID_Indetails.api.Services.TimeOff.Abstraction;
using ID_Indetails.api.Services.WorkEntries.Abstraction;

namespace ID_Indetails.api.Services.WorkEntries.Implementation;

/// <summary>
/// People log only their own work: on Design projects and, those who work in both businesses, on Execution sites, where
/// it also says how far along the work item is now (see <see cref="WorkEntryRules"/> and <see cref="IWorkItemProgress"/>).
/// Someone else's entry reads as not found. Each change locks the person's user row, so overlap
/// checks of two simultaneous changes run one after the other. Work in a closed month never changes unless a super admin
/// reopened it for logging (<see cref="IOpenMonths"/>). Hours put on a day of the person's own time off, or on a company
/// holiday they work, wait for a super admin's approval (<see cref="TimeOffHoursHeldException"/>); the other days take
/// hours as always, time off or not. New
/// work gives way to an excuse that stood in for it (<see cref="IExcuseTrimmer"/>). Time a super admin refused can't be
/// logged over until it is opened again (<see cref="IRefusedTime"/>).
/// </summary>
public sealed class WorkEntryService(
    ICurrentUser currentUser,
    IPermissionService permissions,
    IProjectRepository projects,
    IProjectDepartmentRepository departments,
    IUserRepository users,
    IWorkEntryRepository entries,
    IDomainSettingsService domainSettings,
    IWorkLogNotifier notifier,
    IActivityEventRepository activity,
    IFileClaims fileClaims,
    IUnitOfWork unitOfWork,
    IOvertimeService overtime,
    IProfitFloor floor,
    ITimeOffWatch timeOff,
    IBlockedChangeRepository blockedChanges,
    IOpenMonths openMonths,
    IExcuseTrimmer excuseTrim,
    IRefusedTime refusedTime,
    IHolidayCalendar holidays,
    IPayrollInputs payrollInputs,
    IWorkItemRepository workItems,
    IWorkItemProgress workItemProgress,
    IClock clock) : IWorkEntryService
{
    public bool LetOutsideDepartment { get; set; }

    public bool? DayOffApproval { get; set; }

    public async Task<WorkEntryResponse> CreateAsync(SaveWorkEntryRequest request, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(cancellationToken);
        var settings = await domainSettings.CurrentAsync(DomainCodes.Design, cancellationToken);
        var sites = await SitesOfAsync(request, null, cancellationToken);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await entries.LockPersonAsync(actor.UserId, cancellationToken);
        await workItemProgress.LockSitesAsync(sites, cancellationToken);

        var project = await LoggableProjectAsync(actor, request.ProjectId, settings, cancellationToken);
        await CheckReportAsync(project, request, null, cancellationToken);
        var before = await floor.BeforeAsync(project, cancellationToken);
        var entry = new WorkEntry
        {
            UserId = actor.UserId,
            ProjectId = project.Id,
            Description = request.Description?.Trim() ?? string.Empty,
            StartedAt = WorkEntryRules.AsUtc(request.StartedAt),
            EndedAt = WorkEntryRules.AsUtc(request.EndedAt),
            CreatedAt = clock.UtcNow,
            AttachmentFileId = request.AttachmentFileId is { } fileId ? (await fileClaims.ClaimAsync(fileId, null, cancellationToken)).Id : null,
            OutsideScope = request.OutsideScope ?? false,
            WorkItemId = request.WorkItemId,
            ProgressPct = (byte?)request.ProgressPct,
        };
        Throw(WorkEntryRules.CheckEntry(entry.Description, entry.EndedAt, clock.UtcNow, settings.RequireDescription, settings.AllowFutureEntries));
        Throw(WorkEntryRules.CheckOpenMonth(await openMonths.CurrentAsync(cancellationToken), entry.StartedAt));

        var deleted = await DeleteOthersAsync(actor, request.Deletes, settings, cancellationToken);
        var moves = await ApplyMovesAsync(actor, request.Moves, settings, cancellationToken);
        var moved = moves.Select(m => m.Entry).ToList();
        List<WorkEntryRules.Span> changed = [new WorkEntryRules.Span(0, entry.StartedAt, entry.EndedAt, project.Title), .. moved.Select(SpanOf)];
        await refusedTime.CheckAsync(actor.UserId, changed, cancellationToken);
        await CheckOverlapAsync(actor.UserId, changed, settings, cancellationToken);

        var dayOff = await CheckDaysOffAsync(actor, [(entry, Array.Empty<DateOnly>()), .. moves], cancellationToken);
        entry.TeamId = await DepartmentOnAsync(actor, project, request, holding: dayOff is not null, cancellationToken);
        if (dayOff is { } day)
        {
            throw Held(project, new BlockedRequest<SaveWorkEntryRequest>(project.Id, request), day);
        }

        entries.Add(entry);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await excuseTrim.TrimAsync(entry.UserId, entry.StartedAt, entry.EndedAt, actor.UserId, cancellationToken);

        activity.Add(EntryEvent(entry, project.DomainCode, ActivityEventKinds.WorkEntryLogged, actor.UserId));
        AddMoveEvents(moved, actor.UserId);
        await notifier.NotifyAsync(entry, project, currentUser.FullName, settings.NotifyEntry, cancellationToken);
        await refusedTime.TellLoggedAgainAsync(actor.UserId, currentUser.FullName, changed, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await workItemProgress.RefreshAsync(ItemsOf([entry, .. moved, .. deleted]), actor.UserId, cancellationToken);
        await floor.CheckAsync(before, BlockedChangeKind.WorkEntryCreate,
            new BlockedRequest<SaveWorkEntryRequest>(project.Id, request, DayOffOvertime: DayOffApproval), cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await DescribeAsync(entry.Id, actor, settings, cancellationToken);
    }

    public async Task<WorkEntryResponse> UpdateAsync(long id, SaveWorkEntryRequest request, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(cancellationToken);
        var settings = await domainSettings.CurrentAsync(DomainCodes.Design, cancellationToken);
        var sites = await SitesOfAsync(request, id, cancellationToken);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await entries.LockPersonAsync(actor.UserId, cancellationToken);
        await workItemProgress.LockSitesAsync(sites, cancellationToken);

        var entry = Own(actor, await entries.GetForUpdateAsync(id, cancellationToken));
        if (request.Deletes.Contains(entry.Id))
        {
            Throw(RuleDenial.Invalid(ErrorCodes.ValidationFailed, "deletes", "The entry being saved can't be deleted with it."));
        }

        Throw(WorkEntryRules.CheckOpenMonth(await openMonths.CurrentAsync(cancellationToken), entry.StartedAt, WorkEntryRules.AsUtc(request.StartedAt)));
        Throw(WorkEntryRules.CheckChangeable(entry.CreatedAt, clock.UtcNow, settings.EditWindow, entry.Project.Status, settings.HoldLogging));
        var project = entry.ProjectId == request.ProjectId
            ? entry.Project
            : await LoggableProjectAsync(actor, request.ProjectId, settings, cancellationToken);
        if (project.Id != entry.ProjectId)
        {
            // moved to another project, the hours count in the department the logger is in now
            entry.TeamId = await DepartmentOnAsync(actor, project, null, holding: false, cancellationToken);
        }

        var itemBefore = entry.WorkItemId;
        // an edit on the same project that says neither leaves both as they were
        if (project.Id != entry.ProjectId || request.WorkItemId is not null || request.ProgressPct is not null)
        {
            await CheckReportAsync(project, request, project.Id == entry.ProjectId ? itemBefore : null, cancellationToken);
            entry.WorkItemId = request.WorkItemId;
            entry.ProgressPct = (byte?)request.ProgressPct;
        }

        var before = await floor.BeforeAsync(project, cancellationToken);
        var daysBefore = DaysOf(entry.StartedAt, entry.EndedAt);
        var (startBefore, endBefore) = (entry.StartedAt, entry.EndedAt);

        entry.ProjectId = project.Id;
        entry.Description = request.Description?.Trim() ?? string.Empty;
        entry.StartedAt = WorkEntryRules.AsUtc(request.StartedAt);
        entry.EndedAt = WorkEntryRules.AsUtc(request.EndedAt);
        entry.OutsideScope = request.OutsideScope ?? entry.OutsideScope;
        entry.UpdatedAt = clock.UtcNow;
        if (request.AttachmentFileId != entry.AttachmentFileId)
        {
            // A replaced or removed file is attached to nothing now, so the cleanup job deletes it.
            entry.AttachmentFileId = request.AttachmentFileId is { } fileId ? (await fileClaims.ClaimAsync(fileId, null, cancellationToken)).Id : null;
        }
        Throw(WorkEntryRules.CheckEntry(entry.Description, entry.EndedAt, clock.UtcNow, settings.RequireDescription, settings.AllowFutureEntries));

        var deleted = await DeleteOthersAsync(actor, request.Deletes, settings, cancellationToken);
        var moves = await ApplyMovesAsync(actor, request.Moves.Where(m => m.Id != entry.Id).ToList(), settings, cancellationToken);
        var moved = moves.Select(m => m.Entry).ToList();
        List<WorkEntryRules.Span> changed = [new WorkEntryRules.Span(entry.Id, entry.StartedAt, entry.EndedAt, project.Title), .. moved.Select(SpanOf)];
        // an entry that keeps its times takes no refused time, even where entries may overlap
        var retimed = entry.StartedAt == startBefore && entry.EndedAt == endBefore ? changed[1..] : changed;
        await refusedTime.CheckAsync(actor.UserId, retimed, cancellationToken);
        await CheckOverlapAsync(actor.UserId, changed, settings, cancellationToken);
        if (await CheckDaysOffAsync(actor, [(entry, daysBefore), .. moves], cancellationToken) is { } day)
        {
            throw Held(project, new BlockedRequest<SaveWorkEntryRequest>(project.Id, request, ItemId: entry.Id), day);
        }

        activity.Add(EntryEvent(entry, project.DomainCode, ActivityEventKinds.WorkEntryUpdated, actor.UserId));
        AddMoveEvents(moved, actor.UserId);
        await refusedTime.TellLoggedAgainAsync(actor.UserId, currentUser.FullName, retimed, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await workItemProgress.RefreshAsync([itemBefore, .. ItemsOf([entry, .. moved, .. deleted])], actor.UserId, cancellationToken);
        await floor.CheckAsync(before, BlockedChangeKind.WorkEntryUpdate,
            new BlockedRequest<SaveWorkEntryRequest>(project.Id, request, ItemId: entry.Id, DayOffOvertime: DayOffApproval), cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await DescribeAsync(entry.Id, actor, settings, cancellationToken);
    }

    public async Task<WorkEntryResponse> SetScopeAsync(long id, SetWorkEntryScopeRequest request, CancellationToken cancellationToken = default)
    {
        // An admin's correction: anyone's entry, past the edit window, but never in a closed month.
        var actor = (await ActorAsync(cancellationToken)).Require(PermissionCodes.WorkEntryViewAll);
        var settings = await domainSettings.CurrentAsync(DomainCodes.Design, cancellationToken);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        var entry = await entries.GetForUpdateAsync(id, cancellationToken);
        if (entry is null || !actor.SeesHoursOf(entry.Project.DomainCode))
        {
            throw new NotFoundException("Work entry not found.");
        }

        Throw(WorkEntryRules.CheckOpenMonth(await openMonths.CurrentAsync(cancellationToken), entry.StartedAt));
        if (entry.OutsideScope != request.OutsideScope)
        {
            entry.OutsideScope = request.OutsideScope;
            entry.UpdatedAt = clock.UtcNow;
            activity.Add(EntryEvent(entry, entry.Project.DomainCode, ActivityEventKinds.WorkEntryUpdated, actor.UserId));
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return await DescribeAsync(entry.Id, actor, settings, cancellationToken);
    }

    public async Task DeleteAsync(long id, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(cancellationToken);
        var settings = await domainSettings.CurrentAsync(DomainCodes.Design, cancellationToken);
        var sites = await workItemProgress.SitesOfAsync([], [id], cancellationToken);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await entries.LockPersonAsync(actor.UserId, cancellationToken);
        await workItemProgress.LockSitesAsync(sites, cancellationToken);

        var entry = Own(actor, await entries.GetForUpdateAsync(id, cancellationToken));
        Throw(WorkEntryRules.CheckOpenMonth(await openMonths.CurrentAsync(cancellationToken), entry.StartedAt));
        Throw(WorkEntryRules.CheckChangeable(entry.CreatedAt, clock.UtcNow, settings.EditWindow, entry.Project.Status, settings.HoldLogging));

        entry.DeletedAt = clock.UtcNow;
        activity.Add(EntryEvent(entry, entry.Project.DomainCode, ActivityEventKinds.WorkEntryDeleted, actor.UserId));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await workItemProgress.RefreshAsync(ItemsOf([entry]), actor.UserId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<WorkEntryResponse> RestoreAsync(long id, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(cancellationToken);
        var settings = await domainSettings.CurrentAsync(DomainCodes.Design, cancellationToken);
        var sites = await workItemProgress.SitesOfAsync([], [id], cancellationToken);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await entries.LockPersonAsync(actor.UserId, cancellationToken);
        await workItemProgress.LockSitesAsync(sites, cancellationToken);

        var entry = Own(actor, await entries.GetDeletedForUpdateAsync(id, cancellationToken));
        Throw(WorkEntryRules.CheckOpenMonth(await openMonths.CurrentAsync(cancellationToken), entry.StartedAt));
        Throw(WorkEntryRules.CheckChangeable(entry.CreatedAt, clock.UtcNow, settings.EditWindow, entry.Project.Status, settings.HoldLogging));
        await refusedTime.CheckRestoreAsync(entry.Id, cancellationToken);
        await refusedTime.CheckAsync(actor.UserId, [SpanOf(entry)], cancellationToken);
        await CheckOverlapAsync(actor.UserId, [SpanOf(entry)], settings, cancellationToken);

        entry.DeletedAt = null;
        activity.Add(EntryEvent(entry, entry.Project.DomainCode, ActivityEventKinds.WorkEntryRestored, actor.UserId));
        await refusedTime.TellLoggedAgainAsync(actor.UserId, currentUser.FullName, [SpanOf(entry)], cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await workItemProgress.RefreshAsync(ItemsOf([entry]), actor.UserId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await DescribeAsync(entry.Id, actor, settings, cancellationToken);
    }

    private Task<UserAccess> ActorAsync(CancellationToken cancellationToken)
        => permissions.GetAccessAsync(currentUser.Id, cancellationToken);

    /// <summary>The sites the save may touch: the project it is on, the edited entry's and those of the entries moved or deleted with it.</summary>
    private Task<IReadOnlyList<long>> SitesOfAsync(SaveWorkEntryRequest request, long? entryId, CancellationToken cancellationToken)
        => workItemProgress.SitesOfAsync(
            [request.ProjectId],
            [entryId ?? 0, .. request.Moves.Select(m => m.Id), .. request.Deletes],
            cancellationToken);

    private static IEnumerable<long?> ItemsOf(IEnumerable<WorkEntry> work) => work.Select(e => e.WorkItemId);

    /// <summary>Checks what the work says of its site: the work item, and how far along that is now.</summary>
    /// <param name="current">The item an edited entry is on, which it may stay on after the item was taken off the site.</param>
    private async Task CheckReportAsync(Project project, SaveWorkEntryRequest request, long? current, CancellationToken cancellationToken)
    {
        var items = new List<long>();
        if (project.DomainCode == DomainCodes.Execution)
        {
            // hours let through after a wait keep their item too, even one taken off the site meanwhile
            var onSite = currentUser.IsActing
                ? await workItems.AllForUpdateAsync(project.Id, cancellationToken)
                : await workItems.LiveAsync(project.Id, cancellationToken);
            items.AddRange(onSite.Select(i => i.Id));
        }

        if (current is { } item)
        {
            items.Add(item);
        }

        Throw(WorkItemRules.CheckReport(project.DomainCode, items, request.WorkItemId, request.ProgressPct));
    }

    /// <summary>A project the caller can see and may log work on, that accepts work right now.</summary>
    private async Task<Project> LoggableProjectAsync(UserAccess actor, long projectId, DomainSettings settings, CancellationToken cancellationToken)
    {
        var project = await projects.GetAsync(projectId, cancellationToken);
        if (project is null || !actor.CanSee(project.DomainCode))
        {
            throw new NotFoundException("Project not found.");
        }

        Throw(WorkEntryRules.CheckProject(project.DomainCode, project.Status, settings.HoldLogging, actor.IsHybrid));
        return project;
    }

    /// <summary>
    /// The logger's department, which their hours count in. On a project with departments it must be one of them: new
    /// hours from another are kept until it is added (<paramref name="logged"/>, see <see cref="DepartmentBlockedException"/>);
    /// hours moved there are refused. New hours <paramref name="holding"/> for a day off wait for that first: the
    /// department is checked again once they are approved.
    /// </summary>
    private async Task<long?> DepartmentOnAsync(UserAccess actor, Project project, SaveWorkEntryRequest? logged, bool holding, CancellationToken cancellationToken)
    {
        var department = (await users.GetByIdAsync(actor.UserId, cancellationToken))?.TeamId;
        var onProject = (await departments.ListAsync([project.Id], cancellationToken)).Select(d => d.TeamId).ToList();
        if (ProjectDepartmentRules.MayLog(onProject, department))
        {
            return department;
        }

        if (department is not { } theirs)
        {
            throw ProjectDepartmentRules.NoDepartment().ToException();
        }

        // approved by the project's owner or a super admin: these hours only, under "other"
        if ((LetOutsideDepartment || holding) && logged is not null)
        {
            return theirs;
        }

        var name = (await departments.CandidatesAsync([theirs], cancellationToken)).Single().Name;
        if (logged is null)
        {
            throw new BusinessRuleException(ErrorCodes.DepartmentNotOnProject,
                $"{name} isn't one of {project.Title}'s departments, so these hours can't be moved there. Ask its owner to add it first.");
        }

        throw new DepartmentBlockedException(project.Id, project.Title, project.DomainCode,
            JsonSerializer.Serialize(new BlockedRequest<SaveWorkEntryRequest>(project.Id, logged, DayOffOvertime: DayOffApproval), ProfitFloor.Json),
            actor.UserId, project.OwnerId, theirs, name, currentUser.FullName);
    }

    /// <summary>The company days a piece of work touches.</summary>
    private List<DateOnly> DaysOf(DateTime startedAt, DateTime endedAt)
    {
        var first = clock.ToCompanyDate(WorkEntryRules.AsUtc(startedAt));
        var last = clock.ToCompanyDate(WorkEntryRules.AsUtc(endedAt).AddMinutes(-1));
        return last > first ? [first, last] : [first];
    }

    /// <summary>A day off the change newly puts hours on: of the person's time off, or a company holiday (its name).</summary>
    private sealed record DayOff(DateOnly Day, string? Holiday);

    /// <summary>
    /// The first day off (of the person's time off, or a company holiday they work) that the change puts hours on, when
    /// they had none there: those hours wait for approval. Logged for them (released or forced hours), they are refused,
    /// unless that approval is what is being replayed. Each changed entry is marked as overtime on a day off as approved,
    /// keeps its mark while it stays on one, and loses it once it leaves.
    /// </summary>
    /// <param name="changed">The new, edited and moved entries at their new times, with the days they were on before.</param>
    private async Task<DayOff?> CheckDaysOffAsync(
        UserAccess actor, IReadOnlyList<(WorkEntry Entry, IReadOnlyList<DateOnly> Before)> changed, CancellationToken cancellationToken)
    {
        var pieces = changed
            .Select(c => (c.Entry, Days: new TimeOffRules.EntryDays(c.Before, DaysOf(c.Entry.StartedAt, c.Entry.EndedAt))))
            .ToList();
        var touched = pieces.SelectMany(p => p.Days.Before.Concat(p.Days.After)).ToList();
        var holidayPeriods = await HolidayPeriodsAsync(actor, touched, changed.Select(c => c.Entry).ToList(), cancellationToken);
        var periods = (await timeOff.PeriodsOnAsync(actor.UserId, touched, cancellationToken)).Concat(holidayPeriods).ToList();
        foreach (var (entry, days) in pieces)
        {
            var newlyOff = TimeOffRules.NewDayOff([days], periods) is not null;
            entry.TimeOffOvertime = TimeOffRules.AnyOff(days.After, periods) && (newlyOff ? DayOffApproval == true : entry.TimeOffOvertime);
        }

        var first = TimeOffRules.NewDayOff(pieces.Select(p => p.Days), periods);
        if (first is null || DayOffApproval is not null)
        {
            return null;
        }

        var holiday = holidayPeriods.Any(p => p.IsOff(first.Value)) && !TimeOffRules.AnyOff([first.Value], periods.Except(holidayPeriods).ToList())
            ? (await holidays.DaysAsync(cancellationToken)).GetValueOrDefault(first.Value)
            : null;
        if (currentUser.IsActing)
        {
            Throw(holiday is null ? TimeOffRules.CheckEntryDays([first.Value], periods) : HolidayRules.HoursLoggedForSomeone(first.Value));
        }

        return new DayOff(first.Value, holiday);
    }

    /// <summary>
    /// The company holidays among the days that the person works, as days off: only where the hours ledger applies
    /// (Design employees). Admins and super admins log nothing a holiday could change. A day the holiday starts on at an
    /// hour counts only when their hours run past it and a changed entry reaches past it: hours before it are a normal day's.
    /// </summary>
    private async Task<IReadOnlyList<TimeOffRules.Period>> HolidayPeriodsAsync(
        UserAccess actor, IReadOnlyList<DateOnly> days, IReadOnlyList<WorkEntry> changed, CancellationToken cancellationToken)
    {
        if (actor.Role != RoleCodes.Employee || actor.Domain != DomainCodes.Design)
        {
            return [];
        }

        var holidayDays = (await holidays.DaysAsync(cancellationToken)).Keys.ToHashSet();
        if (!days.Any(holidayDays.Contains))
        {
            return [];
        }

        var calendar = (await payrollInputs.CalendarsAsync([actor.UserId], cancellationToken))[actor.UserId];
        bool OnHoliday(DateOnly day)
            => calendar.HolidayStartOn(day) is not { } start
                ? calendar.HoursOn(day) is not null
                : HolidayRules.LeavesHoliday(calendar.HoursOn(day), start)
                    && changed.Any(e => HolidayRules.Reaches(
                        day, start, clock.ToCompanyTime(WorkEntryRules.AsUtc(e.StartedAt)), clock.ToCompanyTime(WorkEntryRules.AsUtc(e.EndedAt))));
        return HolidayRules.PeriodsOn(days, holidayDays, OnHoliday);
    }

    /// <summary>The change, kept for the super admins: hours on a day of the person's own time off, or on a company holiday.</summary>
    private TimeOffHoursHeldException Held(Project project, BlockedRequest<SaveWorkEntryRequest> request, DayOff dayOff)
        => new(project.Id, project.Title, project.DomainCode, JsonSerializer.Serialize(request, ProfitFloor.Json), currentUser.Id, currentUser.FullName,
            dayOff.Day, dayOff.Holiday);

    /// <summary>Other people's entries read as not found, whatever the caller may view.</summary>
    private static WorkEntry Own(UserAccess actor, WorkEntry? entry)
        => entry is not null && entry.UserId == actor.UserId ? entry : throw new NotFoundException("Work entry not found.");

    /// <summary>
    /// Deletes the caller's other entries the timeline deleted, with the same checks as deleting one on its own.
    /// Saved at once, within the transaction, so the overlap check no longer sees them. Returns them.
    /// </summary>
    private async Task<IReadOnlyList<WorkEntry>> DeleteOthersAsync(
        UserAccess actor, IReadOnlyList<long> ids, DomainSettings settings, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var tracked = await entries.ListOwnForUpdateAsync(actor.UserId, ids, cancellationToken);
        foreach (var id in ids)
        {
            var entry = tracked.SingleOrDefault(e => e.Id == id) ?? throw new NotFoundException("Work entry not found.");
            Throw(WorkEntryRules.CheckOpenMonth(await openMonths.CurrentAsync(cancellationToken), entry.StartedAt));
            Throw(WorkEntryRules.CheckChangeable(entry.CreatedAt, clock.UtcNow, settings.EditWindow, entry.Project.Status, settings.HoldLogging));

            entry.DeletedAt = clock.UtcNow;
            activity.Add(EntryEvent(entry, entry.Project.DomainCode, ActivityEventKinds.WorkEntryDeleted, actor.UserId));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return tracked;
    }

    /// <summary>Moves the caller's other entries to their new times; each with the days it was on before.</summary>
    private async Task<IReadOnlyList<(WorkEntry Entry, IReadOnlyList<DateOnly> Before)>> ApplyMovesAsync(
        UserAccess actor,
        IReadOnlyList<WorkEntryMoveRequest> moves,
        DomainSettings settings,
        CancellationToken cancellationToken)
    {
        if (moves.Count == 0)
        {
            return [];
        }

        var tracked = await entries.ListOwnForUpdateAsync(actor.UserId, moves.Select(m => m.Id).ToList(), cancellationToken);
        var result = new List<(WorkEntry Entry, IReadOnlyList<DateOnly> Before)>();
        foreach (var move in moves)
        {
            var entry = tracked.SingleOrDefault(e => e.Id == move.Id) ?? throw new NotFoundException("Work entry not found.");
            Throw(WorkEntryRules.CheckOpenMonth(await openMonths.CurrentAsync(cancellationToken), entry.StartedAt, WorkEntryRules.AsUtc(move.StartedAt)));
            Throw(WorkEntryRules.CheckChangeable(entry.CreatedAt, clock.UtcNow, settings.EditWindow, entry.Project.Status, settings.HoldLogging));

            result.Add((entry, DaysOf(entry.StartedAt, entry.EndedAt)));
            entry.StartedAt = WorkEntryRules.AsUtc(move.StartedAt);
            entry.EndedAt = WorkEntryRules.AsUtc(move.EndedAt);
            entry.UpdatedAt = clock.UtcNow;
            Throw(WorkEntryRules.CheckEntry(entry.Description, entry.EndedAt, clock.UtcNow, requireDescription: false, settings.AllowFutureEntries));
        }

        return result;
    }

    private async Task CheckOverlapAsync(
        long userId,
        IReadOnlyList<WorkEntryRules.Span> changed,
        DomainSettings settings,
        CancellationToken cancellationToken)
    {
        if (settings.AllowOverlap)
        {
            return;
        }

        var from = changed.Min(s => s.Start);
        var to = changed.Max(s => s.End);
        var others = await entries.SpansAsync(userId, from, to, cancellationToken);
        // hours waiting for approval hold their time too
        var waiting = WaitingHours.Spans(await blockedChanges.WaitingHoursAsync(userId, cancellationToken), ProfitFloor.Json, from, to);
        Throw(WorkEntryRules.CheckOverlap(changed, [.. others, .. waiting]));
    }

    private void AddMoveEvents(IEnumerable<WorkEntry> moved, long actorId)
    {
        foreach (var entry in moved)
        {
            activity.Add(EntryEvent(entry, entry.Project.DomainCode, ActivityEventKinds.WorkEntryUpdated, actorId));
        }
    }

    private static WorkEntryRules.Span SpanOf(WorkEntry entry) => new(entry.Id, entry.StartedAt, entry.EndedAt, entry.Project.Title);

    private async Task<WorkEntryResponse> DescribeAsync(long id, UserAccess actor, DomainSettings settings, CancellationToken cancellationToken)
    {
        var view = await entries.GetViewAsync(id, cancellationToken) ?? throw new NotFoundException("Work entry not found.");
        return WorkEntryMapper.ToResponse(
            view, actor.UserId, settings, clock, await overtime.OvertimeOfAsync([view], cancellationToken), await openMonths.CurrentAsync(cancellationToken));
    }

    /// <param name="business">The business of the project the work is on now.</param>
    private ActivityEvent EntryEvent(WorkEntry entry, string business, string kind, long actorId) => new()
    {
        DomainCode = business,
        Kind = kind,
        OccurredAt = clock.UtcNow,
        ActorId = actorId,
        ProjectId = entry.ProjectId,
        SubjectType = "work_entry",
        SubjectId = entry.Id,
        Payload = JsonSerializer.Serialize(new { minutes = (int)(entry.EndedAt - entry.StartedAt).TotalMinutes }),
    };

    private static void Throw(RuleDenial? denial)
    {
        if (denial is not null)
        {
            throw denial.ToException();
        }
    }
}
