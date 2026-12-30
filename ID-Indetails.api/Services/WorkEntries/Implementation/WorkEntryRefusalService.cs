using System.Text.Json;
using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Auth;
using ID_Indetails.api.Business.Payroll;
using ID_Indetails.api.Business.WorkEntries;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.WorkEntries;
using ID_Indetails.api.DTO.Response.WorkEntries;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Activity.Abstraction;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Payroll.Abstraction;
using ID_Indetails.api.Repositories.Projects.Abstraction;
using ID_Indetails.api.Repositories.WorkEntries.Abstraction;
using ID_Indetails.api.Services.Auth.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Execution.Abstraction;
using ID_Indetails.api.Services.Files.Implementation;
using ID_Indetails.api.Services.Notifications.Abstraction;
using ID_Indetails.api.Services.Payroll.Abstraction;
using ID_Indetails.api.Services.Projects.Implementation;
using ID_Indetails.api.Services.Settings.Abstraction;
using ID_Indetails.api.Services.WorkEntries.Abstraction;

namespace ID_Indetails.api.Services.WorkEntries.Implementation;

/// <summary>
/// A refused stretch becomes a soft-deleted entry of its own, so every total, salary and project cost leaves it out by
/// itself, and what it said of a site's progress no longer counts. The log keeps its first remaining piece, with its
/// comments and file; further pieces are new entries. Each
/// change locks the person's row, like the changes they make themselves (<see cref="WorkEntryService"/>).
/// </summary>
public sealed class WorkEntryRefusalService(
    ICurrentUser currentUser,
    IPermissionService permissions,
    IWorkEntryRepository entries,
    IWorkEntryRefusalRepository refusals,
    IBlockedChangeRepository blockedChanges,
    IDomainSettingsService domainSettings,
    IOpenMonths openMonths,
    IPayrollRepository payroll,
    IPayrollInputs payrollInputs,
    IHourExcuseRepository excuses,
    IExcuseTrimmer excuseTrim,
    IActivityEventRepository activity,
    INotificationSender notifications,
    IWorkItemProgress workItemProgress,
    IUnitOfWork unitOfWork,
    IClock clock) : IWorkEntryRefusalService
{
    private sealed record LogCut(WorkEntry Log, RefusalRules.Cut Cut);

    public async Task<IReadOnlyList<RefusedHoursResponse>> ListAsync(RefusalListQuery query, CancellationToken cancellationToken = default)
    {
        var actor = await permissions.GetAccessAsync(currentUser.Id, cancellationToken);
        if (!actor.CanSee(DomainCodes.Design))
        {
            return [];
        }

        var userId = actor.Has(PermissionCodes.WorkEntryViewAll) ? query.UserId : actor.UserId;
        return await DaysAsync(actor, userId, query.From, query.To, cancellationToken);
    }

    public async Task<RefusalPreviewResponse> PreviewAsync(RefusalPreviewRequest request, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(request.UserId, cancellationToken);
        var (day, cuts) = await CutsAsync(actor, request, cancellationToken);
        var month = WorkStats.MonthStartOf(day);
        var person = (await payroll.UsersAsync([request.UserId], cancellationToken)).Single();
        var input = (await payrollInputs.ForAsync([person], [month], cancellationToken)).Single().Input;

        // the pieces kept of a log beyond the first have no id yet
        var newId = 0L;
        var kept = cuts.ToDictionary(
            c => c.Log.Id,
            c => (IReadOnlyList<Overtime.Work>)c.Cut.Kept.Select((k, i) => WorkOf(k, i == 0 ? c.Log.Id : --newId, c.Log.TimeOffOvertime)).ToList());
        var (before, after) = RefusalEffect.Of(input, day, kept);
        var withPay = actor.Has(PermissionCodes.SalaryView);
        return new RefusalPreviewResponse(
            day,
            (int)cuts.Sum(c => c.Cut.Refused.Sum(r => r.Minutes)),
            ToResponse(before, withPay),
            ToResponse(after, withPay),
            await excuses.GaveWayAsync(request.UserId, month, cancellationToken));
    }

    public async Task<IReadOnlyList<RefusedHoursResponse>> RefuseAsync(RefuseHoursRequest request, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(request.UserId, cancellationToken);
        var sites = await workItemProgress.SitesOfAsync([], request.Logs.Select(l => l.EntryId).ToList(), cancellationToken);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await entries.LockPersonAsync(request.UserId, cancellationToken);
        await workItemProgress.LockSitesAsync(sites, cancellationToken);

        var (day, cuts) = await CutsAsync(actor, request, cancellationToken);
        var now = clock.UtcNow;
        var added = new List<WorkEntryRefusal>();
        foreach (var (log, cut) in cuts)
        {
            var (start, end) = (log.StartedAt, log.EndedAt);
            foreach (var part in cut.Refused)
            {
                var refused = cut.Kept.Count == 0 ? log : PieceOf(log, part);
                refused.DeletedAt = now;
                added.Add(new WorkEntryRefusal
                {
                    WorkEntry = refused,
                    LogStartedAt = start,
                    LogEndedAt = end,
                    Reason = request.Reason.Trim(),
                    RefusedById = actor.UserId,
                    RefusedAt = now,
                    RelogOpenedById = request.AllowRelog ? actor.UserId : null,
                    RelogOpenedAt = request.AllowRelog ? now : null,
                });
            }

            foreach (var piece in cut.Kept.Skip(1))
            {
                entries.Add(PieceOf(log, piece));
            }

            if (cut.Kept.Count > 0)
            {
                (log.StartedAt, log.EndedAt) = (cut.Kept[0].Start, cut.Kept[0].End);
                log.UpdatedAt = now;
            }
        }

        added.ForEach(refusals.Add);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        added.ForEach(r => Record(r.WorkEntry, ActivityEventKinds.WorkEntryRefused, actor.UserId));
        await TellAsync(NotificationKinds.HoursRefused, request.UserId,
            new { day, minutes = MinutesOf(added), reason = request.Reason.Trim(), relogOpen = request.AllowRelog }, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await workItemProgress.RefreshAsync(cuts.Select(c => c.Log.WorkItemId), actor.UserId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await DaysAsync(actor, request.UserId, day, day, cancellationToken);
    }

    public async Task<IReadOnlyList<RefusedHoursResponse>> OpenAsync(OpenRefusedDayRequest request, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(request.UserId, cancellationToken);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await entries.LockPersonAsync(request.UserId, cancellationToken);

        var blocked = await refusals.BlockedForUpdateAsync(
            request.UserId, clock.CompanyDayStartUtc(request.Day), clock.CompanyDayStartUtc(request.Day.AddDays(1)), cancellationToken);
        if (blocked.Count == 0)
        {
            throw new NotFoundException("There are no refused hours to open on that day.");
        }

        await CheckOpenMonthAsync(blocked.Select(r => r.WorkEntry), cancellationToken);
        foreach (var refusal in blocked)
        {
            refusal.RelogOpenedById = actor.UserId;
            refusal.RelogOpenedAt = clock.UtcNow;
            Record(refusal.WorkEntry, ActivityEventKinds.WorkEntryRefusalOpened, actor.UserId);
        }

        await TellAsync(NotificationKinds.HoursRefusalChanged, request.UserId,
            new { day = request.Day, minutes = MinutesOf(blocked), change = "opened" }, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await DaysAsync(actor, request.UserId, request.Day, request.Day, cancellationToken);
    }

    public async Task UndoAsync(long id, CancellationToken cancellationToken = default)
    {
        var settings = await domainSettings.CurrentAsync(DomainCodes.Design, cancellationToken);
        var hours = await refusals.EntryOfAsync(id, cancellationToken) ?? throw NotFound();
        var userId = hours.UserId;
        var actor = await ActorAsync(userId, cancellationToken);
        var sites = await workItemProgress.SitesOfAsync([hours.ProjectId], [], cancellationToken);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await entries.LockPersonAsync(userId, cancellationToken);
        await workItemProgress.LockSitesAsync(sites, cancellationToken);

        var refusal = await refusals.GetForUpdateAsync(id, cancellationToken);
        if (refusal is null || refusal.UndoneAt is not null || !actor.SeesHoursOf(refusal.WorkEntry.Project.DomainCode))
        {
            throw NotFound();
        }

        var entry = refusal.WorkEntry;
        await CheckOpenMonthAsync([entry], cancellationToken);
        // where logs may overlap, only what came after the refusal took its time
        var loggedAgain = await refusals.HasWorkAsync(
                userId, entry.StartedAt, entry.EndedAt, settings.AllowOverlap ? refusal.RefusedAt : null, cancellationToken)
            || WaitingHours.Spans(await blockedChanges.WaitingHoursAsync(userId, cancellationToken), ProfitFloor.Json, entry.StartedAt, entry.EndedAt).Count > 0;
        RefusalRules.CheckUndo(loggedAgain).ThrowIfDenied();

        entry.DeletedAt = null;
        refusal.UndoneById = actor.UserId;
        refusal.UndoneAt = clock.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await excuseTrim.TrimAsync(userId, entry.StartedAt, entry.EndedAt, actor.UserId, cancellationToken);

        Record(entry, ActivityEventKinds.WorkEntryRefusalUndone, actor.UserId);
        await TellAsync(NotificationKinds.HoursRefusalChanged, userId,
            new { day = clock.ToCompanyDate(entry.StartedAt), minutes = MinutesOf([refusal]), change = "undone" }, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await workItemProgress.RefreshAsync([entry.WorkItemId], actor.UserId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<UserAccess> ActorAsync(long loggerId, CancellationToken cancellationToken)
    {
        var actor = (await permissions.GetAccessAsync(currentUser.Id, cancellationToken)).Require(PermissionCodes.WorkEntryRefuse);
        RefusalRules.CheckPerson(actor.UserId, loggerId).ThrowIfDenied();
        return actor;
    }

    /// <summary>The person's logs cut as asked, checked: all still as the caller saw them, of one day, in an open month.</summary>
    private async Task<(DateOnly Day, IReadOnlyList<LogCut> Cuts)> CutsAsync(
        UserAccess actor, RefusalPreviewRequest request, CancellationToken cancellationToken)
    {
        var logs = (await entries.ListOwnForUpdateAsync(request.UserId, request.Logs.Select(l => l.EntryId).ToList(), cancellationToken))
            .Where(e => actor.SeesHoursOf(e.Project.DomainCode))
            .ToDictionary(e => e.Id);
        var cuts = new List<LogCut>();
        foreach (var asked in request.Logs)
        {
            var log = logs.GetValueOrDefault(asked.EntryId) ?? throw RefusalRules.HoursChanged().ToException();
            var whole = new RefusalRules.Stretch(log.StartedAt, log.EndedAt);
            var parts = asked.Parts.Select(p => StretchOf(p.StartedAt, p.EndedAt)).ToList();
            RefusalRules.CheckParts(whole, StretchOf(asked.StartedAt, asked.EndedAt), parts).ThrowIfDenied();
            cuts.Add(new LogCut(log, RefusalRules.Split(whole, parts)));
        }

        await CheckOpenMonthAsync(logs.Values, cancellationToken);
        var days = logs.Values.Select(e => clock.ToCompanyDate(e.StartedAt)).Distinct().ToList();
        RefusalRules.CheckOneDay(days).ThrowIfDenied();
        return (days[0], cuts);
    }

    private async Task CheckOpenMonthAsync(IEnumerable<WorkEntry> work, CancellationToken cancellationToken)
        => WorkEntryRules.CheckOpenMonth(await openMonths.CurrentAsync(cancellationToken), work.Select(e => e.StartedAt).ToArray()).ThrowIfDenied();

    private static RefusalRules.Stretch StretchOf(DateTime start, DateTime end) => new(WorkEntryRules.AsUtc(start), WorkEntryRules.AsUtc(end));

    /// <summary>A stretch of a log as an entry of its own. The log's comments and file stay with the log.</summary>
    private static WorkEntry PieceOf(WorkEntry log, RefusalRules.Stretch stretch) => new()
    {
        UserId = log.UserId,
        ProjectId = log.ProjectId,
        Project = log.Project,
        Description = log.Description,
        WorkItemId = log.WorkItemId,
        ProgressPct = log.ProgressPct,
        StartedAt = stretch.Start,
        EndedAt = stretch.End,
        OutsideScope = log.OutsideScope,
        TeamId = log.TeamId,
        TimeOffOvertime = log.TimeOffOvertime,
        CreatedAt = log.CreatedAt,
    };

    private Overtime.Work WorkOf(RefusalRules.Stretch stretch, long id, bool allOvertime)
    {
        var start = clock.ToCompanyTime(stretch.Start);
        return new Overtime.Work(id, DateOnly.FromDateTime(start), (int)start.TimeOfDay.TotalMinutes, (int)stretch.Minutes, allOvertime);
    }

    private static int MinutesOf(IEnumerable<WorkEntryRefusal> refused)
        => (int)refused.Sum(r => (r.WorkEntry.EndedAt - r.WorkEntry.StartedAt).TotalMinutes);

    private Task TellAsync(string kind, long userId, object payload, CancellationToken cancellationToken)
        => notifications.SendAsync(
            new NotificationDraft(kind, currentUser.Id, DomainCodes.Design, null, null, null, payload), [userId], cancellationToken);

    private void Record(WorkEntry entry, string kind, long actorId) => activity.Add(new ActivityEvent
    {
        DomainCode = entry.Project.DomainCode,
        Kind = kind,
        OccurredAt = clock.UtcNow,
        ActorId = actorId,
        ProjectId = entry.ProjectId,
        SubjectType = "work_entry",
        SubjectId = entry.Id,
        Payload = JsonSerializer.Serialize(new { minutes = (int)(entry.EndedAt - entry.StartedAt).TotalMinutes, userId = entry.UserId }),
    });

    /// <summary>The refused hours of those days: one's own, and other people's where the caller sees their hours.</summary>
    private async Task<IReadOnlyList<RefusedHoursResponse>> DaysAsync(
        UserAccess actor, long? userId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
        => (await refusals.ListAsync(userId, clock.CompanyDayStartUtc(from), clock.CompanyDayStartUtc(to.AddDays(1)), cancellationToken))
            .Where(r => r.Entry.UserId == actor.UserId || actor.SeesHoursOf(r.Entry.ProjectDomain))
            .Select(r => ToResponse(r, clock))
            .ToList();

    internal static RefusedHoursResponse ToResponse(RefusalView r, IClock clock) => new(
        r.Id,
        clock.ToCompanyDate(r.Entry.StartedAt),
        new WorkEntryPersonResponse(r.Entry.UserId, r.Entry.UserName),
        new WorkEntryProjectResponse(r.Entry.ProjectId, r.Entry.ProjectTitle, r.Entry.ProjectIcon, r.Entry.ProjectTint, r.Entry.ProjectDomain),
        r.Entry.Description,
        r.Entry.StartedAt,
        r.Entry.EndedAt,
        r.Entry.Minutes,
        r.LogStartedAt,
        r.LogEndedAt,
        r.Reason,
        new WorkEntryPersonResponse(r.RefusedById, r.RefusedByName),
        r.RefusedAt,
        r.RelogOpen,
        r.Entry.Attachment is { } file ? FileMapper.ToResponse(file) : null);

    private static RefusalFiguresResponse ToResponse(RefusalEffect.Figures f, bool withPay)
        => new(f.DayMinutes, f.ShortMinutes, withPay ? f.Pay : null, withPay ? f.Currency : null);

    private static NotFoundException NotFound() => new("Refused hours not found.");
}
