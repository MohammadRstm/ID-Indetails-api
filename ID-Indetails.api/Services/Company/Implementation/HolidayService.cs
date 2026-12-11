using System.Text.Json;
using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Company;
using ID_Indetails.api.Business.TimeOff;
using ID_Indetails.api.Business.WorkingTime;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Company;
using ID_Indetails.api.DTO.Response.Company;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Activity.Abstraction;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Company.Abstraction;
using ID_Indetails.api.Repositories.TimeOff.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Company.Abstraction;
using ID_Indetails.api.Services.Notifications.Abstraction;
using ID_Indetails.api.Services.Payroll.Abstraction;
using Microsoft.Extensions.Caching.Memory;

namespace ID_Indetails.api.Services.Company.Implementation;

public sealed class HolidayCalendar(IHolidayRepository holidays, IMemoryCache cache) : IHolidayCalendar
{
    private const string CacheKey = "company:holidays";

    private sealed record Cached(IReadOnlyDictionary<DateOnly, string> Days, IReadOnlyDictionary<DateOnly, int> Starts);

    public async Task<IReadOnlyDictionary<DateOnly, string>> DaysAsync(CancellationToken cancellationToken = default)
        => (await LoadAsync(cancellationToken)).Days;

    public async Task<IReadOnlyDictionary<DateOnly, int>> StartsAsync(CancellationToken cancellationToken = default)
        => (await LoadAsync(cancellationToken)).Starts;

    private async Task<Cached> LoadAsync(CancellationToken cancellationToken)
        => (await cache.GetOrCreateAsync(CacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            var days = (await holidays.ListAsync(cancellationToken)).SelectMany(h => h.Days.Select(d => (Day: d, h.Name))).ToList();
            return new Cached(
                days.ToDictionary(d => d.Day.Day, d => d.Name),
                days.Where(d => d.Day.StartMinute is not null).ToDictionary(d => d.Day.Day, d => (int)d.Day.StartMinute!.Value));
        }))!;

    public void Forget() => cache.Remove(CacheKey);
}

/// <summary>
/// Company holidays (see <see cref="HolidayRules"/>): set by holders of <c>working_time:manage</c>, on any day from
/// <see cref="HolidayRules.FirstDay"/>, closed months included, since pay follows live. Adding or removing days marks the
/// hours already logged on them as overtime, or takes the mark back off. Every active staff member is told of each
/// change; clients never are.
/// </summary>
public sealed class HolidayService(
    ICurrentUser currentUser,
    IHolidayRepository holidays,
    IHolidayCalendar calendar,
    IPayrollInputs payrollInputs,
    ITimeOffRepository timeOff,
    IActivityEventRepository activity,
    INotificationSender notifications,
    IUnitOfWork unitOfWork,
    IClock clock) : IHolidayService
{
    public async Task<IReadOnlyList<HolidayResponse>> ListAsync(int? year, CancellationToken cancellationToken = default)
    {
        var shown = year ?? clock.CompanyToday.Year;
        return (await holidays.ListAsync(cancellationToken))
            .Where(h => h.Days.Any(d => d.Day.Year == shown))
            .Select(ToResponse)
            .OrderBy(h => h.Days[0])
            .ToList();
    }

    public async Task<HolidayHoursResponse> HoursAsync(IReadOnlyList<DateOnly> days, CancellationToken cancellationToken = default)
    {
        var set = days.ToHashSet();
        var hours = await EntriesOnAsync(set, cancellationToken);
        return new HolidayHoursResponse(hours.Where(h => h.Days.Any(d => set.Contains(d) && h.Calendar.HoursOn(d) is not null))
            .Select(h => h.Entry.UserId)
            .Distinct()
            .Count());
    }

    public Task<HolidayResponse> AddAsync(SaveHolidayRequest request, CancellationToken cancellationToken = default)
        => SaveAsync(null, request, cancellationToken);

    public Task<HolidayResponse> UpdateAsync(long id, SaveHolidayRequest request, CancellationToken cancellationToken = default)
        => SaveAsync(id, request, cancellationToken);

    public async Task DeleteAsync(long id, CancellationToken cancellationToken = default)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var holiday = await holidays.GetForUpdateAsync(id, cancellationToken) ?? throw new NotFoundException("Holiday not found.");
        var days = holiday.Days.Select(d => d.Day).Order().ToList();

        // the event keeps the name and days: the holiday itself is gone
        activity.Add(Event(holiday.Id, "removed", holiday.Name, days));
        holidays.Remove(holiday);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await RemarkAsync(days.ToHashSet(), cancellationToken);
        await NotifyAsync(NotificationKinds.HolidayRemoved, holiday.Id, holiday.Name, days, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        calendar.Forget();
    }

    private async Task<HolidayResponse> SaveAsync(long? id, SaveHolidayRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        var days = request.Days.Distinct().Order().ToList();
        var starts = (request.Starts ?? []).Select(s => (s.Day, s.Minute)).ToList();
        HolidayRules.CheckStarts(days, starts).ThrowIfDenied();
        var startOf = starts.ToDictionary(s => s.Day, s => (short?)s.Minute);

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var holiday = id is { } existing
            ? await holidays.GetForUpdateAsync(existing, cancellationToken) ?? throw new NotFoundException("Holiday not found.")
            : new CompanyHoliday { CreatedAt = clock.UtcNow, CreatedById = currentUser.Id };
        HolidayRules.Check(days, await holidays.TakenAsync(days, id, cancellationToken)).ThrowIfDenied();

        var before = holiday.Days.Select(d => d.Day).ToHashSet();
        // a day that stays but starts at another time (or none) changes its hours too
        var restarted = holiday.Days.Where(d => days.Contains(d.Day) && d.StartMinute != startOf.GetValueOrDefault(d.Day)).Select(d => d.Day).ToList();
        holiday.Name = name;
        holiday.Days.RemoveAll(d => !days.Contains(d.Day));
        foreach (var day in holiday.Days)
        {
            day.StartMinute = startOf.GetValueOrDefault(day.Day);
        }

        holiday.Days.AddRange(days.Where(d => !before.Contains(d)).Select(d => new CompanyHolidayDay { Day = d, StartMinute = startOf.GetValueOrDefault(d) }));
        if (id is null)
        {
            holidays.Add(holiday);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        // the days added and the days taken away are the ones whose hours change
        var touched = before.ToHashSet();
        touched.SymmetricExceptWith(days);
        touched.UnionWith(restarted);
        await RemarkAsync(touched, cancellationToken);

        activity.Add(Event(holiday.Id, id is null ? "added" : "changed", name, days, starts));
        await NotifyAsync(id is null ? NotificationKinds.HolidayAdded : NotificationKinds.HolidayChanged, holiday.Id, name, days, cancellationToken, starts);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        calendar.Forget();

        return ToResponse(holiday);
    }

    /// <summary>
    /// The hours on <paramref name="touched"/> days follow the holidays as they now stand: an entry on a holiday the
    /// person works is overtime (on a day that starts at an hour, one reaching past it, where their hours do too); one no
    /// longer on a holiday (nor on a day of their time off) is normal hours again.
    /// </summary>
    private async Task RemarkAsync(IReadOnlySet<DateOnly> touched, CancellationToken cancellationToken)
    {
        if (touched.Count == 0)
        {
            return;
        }

        var holidayDays = (await holidays.ListAsync(cancellationToken)).SelectMany(h => h.Days).ToDictionary(d => d.Day, d => (int?)d.StartMinute);
        var hours = await EntriesOnAsync(touched, cancellationToken);
        if (hours.Count == 0)
        {
            return;
        }

        var periods = (await timeOff.GrantedAsync(hours.Select(h => h.Entry.UserId).Distinct().ToList(), touched.Min(), touched.Max(), cancellationToken))
            .ToLookup(p => p.UserId, p => p.Period);
        foreach (var (entry, days, personCalendar) in hours)
        {
            var (start, end) = (clock.ToCompanyTime(entry.StartedAt), clock.ToCompanyTime(entry.EndedAt));
            bool OnHoliday(DateOnly d)
                => holidayDays.TryGetValue(d, out var from)
                    && (from is { } minute ? HolidayRules.LeavesHoliday(personCalendar.HoursOn(d), minute) : personCalendar.HoursOn(d) is not null)
                    && HolidayRules.Reaches(d, from, start, end);
            if (days.Any(OnHoliday))
            {
                entry.TimeOffOvertime = true;
            }
            else if (!TimeOffRules.AnyOff(days, periods[entry.UserId].ToList()))
            {
                entry.TimeOffOvertime = false;
            }
        }
    }

    /// <summary>Design employees' entries touching the days, each with its company days and the person's calendar.</summary>
    private async Task<List<(WorkEntry Entry, IReadOnlyList<DateOnly> Days, PersonCalendar Calendar)>> EntriesOnAsync(
        IReadOnlySet<DateOnly> days, CancellationToken cancellationToken)
    {
        if (days.Count == 0)
        {
            return [];
        }

        // one query per run of following days, so days months apart don't load everything between them
        var entries = new List<WorkEntry>();
        foreach (var (from, to) in Runs(days))
        {
            entries.AddRange(await holidays.DesignEntriesAsync(clock.FromCompanyTime(from, 0), clock.FromCompanyTime(to.AddDays(1), 0), cancellationToken));
        }

        entries = entries.DistinctBy(e => e.Id).ToList();
        var calendars = await payrollInputs.CalendarsAsync(entries.Select(e => e.UserId).Distinct().ToList(), cancellationToken);
        return entries
            .Select(e => (Entry: e, Days: DaysOf(e), Calendar: calendars[e.UserId]))
            .Where(e => e.Days.Any(days.Contains))
            .ToList();
    }

    private static IEnumerable<(DateOnly From, DateOnly To)> Runs(IEnumerable<DateOnly> days)
    {
        DateOnly? from = null, to = null;
        foreach (var day in days.Order())
        {
            if (to is { } last && day == last.AddDays(1))
            {
                to = day;
                continue;
            }

            if (from is not null)
            {
                yield return (from.Value, to!.Value);
            }

            (from, to) = (day, day);
        }

        if (from is not null)
        {
            yield return (from.Value, to!.Value);
        }
    }

    /// <summary>The company days an entry is on: the day it starts, and the day it ends if that's later.</summary>
    private IReadOnlyList<DateOnly> DaysOf(WorkEntry entry)
    {
        var first = clock.ToCompanyDate(entry.StartedAt);
        var last = clock.ToCompanyDate(entry.EndedAt.AddMinutes(-1));
        return last > first ? [first, last] : [first];
    }

    private ActivityEvent Event(long holidayId, string change, string name, IReadOnlyList<DateOnly> days, IReadOnlyList<(DateOnly Day, int Minute)>? starts = null) => new()
    {
        Kind = ActivityEventKinds.HolidayChanged,
        OccurredAt = clock.UtcNow,
        ActorId = currentUser.Id,
        SubjectType = "holiday",
        SubjectId = holidayId,
        Payload = JsonSerializer.Serialize(new { change, name, days, starts = (starts ?? []).Select(s => new { day = s.Day, minute = s.Minute }) }),
    };

    /// <summary>Every active staff member: each domain's people and the super admins. Clients aren't users, so never them.</summary>
    private async Task NotifyAsync(
        string kind, long holidayId, string name, IReadOnlyList<DateOnly> days, CancellationToken cancellationToken, IReadOnlyList<(DateOnly Day, int Minute)>? starts = null)
    {
        var staff = new List<long>(await notifications.SuperAdminsAsync(cancellationToken));
        foreach (var domain in DomainCodes.All)
        {
            staff.AddRange(await notifications.DomainMembersAsync(domain, cancellationToken));
        }

        await notifications.SendAsync(
            new NotificationDraft(kind, currentUser.Id, null, null, "holiday", holidayId,
                new { name, days, firstDay = days[0], lastDay = days[^1], starts = (starts ?? []).Select(s => new { day = s.Day, minute = s.Minute }) }),
            staff,
            cancellationToken);
    }

    private static HolidayResponse ToResponse(CompanyHoliday holiday)
        => new(holiday.Id, holiday.Name, holiday.Days.Select(d => d.Day).Order().ToList(),
            holiday.Days.Where(d => d.StartMinute is not null).OrderBy(d => d.Day).Select(d => new HolidayStartResponse(d.Day, d.StartMinute!.Value)).ToList());
}
