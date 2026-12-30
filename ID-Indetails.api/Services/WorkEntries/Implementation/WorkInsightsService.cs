using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Auth;
using ID_Indetails.api.Business.Billing;
using ID_Indetails.api.Business.Employees;
using ID_Indetails.api.Business.Finance;
using ID_Indetails.api.Business.Meetings;
using ID_Indetails.api.Business.WorkEntries;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.WorkEntries;
using ID_Indetails.api.DTO.Response.WorkEntries;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Activity.Abstraction;
using ID_Indetails.api.Repositories.Company.Abstraction;
using ID_Indetails.api.Repositories.Finance.Abstraction;
using ID_Indetails.api.Repositories.Meetings.Abstraction;
using ID_Indetails.api.Repositories.Projects.Abstraction;
using ID_Indetails.api.Repositories.WorkEntries.Abstraction;
using ID_Indetails.api.Services.Auth.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Finance.Abstraction;
using ID_Indetails.api.Services.Payroll.Abstraction;
using ID_Indetails.api.Services.Realtime.Abstraction;
using ID_Indetails.api.Services.Settings.Abstraction;
using ID_Indetails.api.Services.WorkEntries.Abstraction;

namespace ID_Indetails.api.Services.WorkEntries.Implementation;

/// <summary>
/// Calculated from the entries on each request (see <see cref="WorkStats"/>). Labour cost is only included for
/// callers with <c>financial:view</c>, and is priced by the shared finance calculator.
/// </summary>
public sealed class WorkInsightsService(
    ICurrentUser currentUser,
    IPermissionService permissions,
    IProjectRepository projects,
    IWorkEntryRepository entries,
    ICompanyRepository company,
    IProjectFinanceRepository financeSources,
    IProjectFinanceService projectFinance,
    IDomainSettingsService domainSettings,
    IMeetingRepository meetings,
    IActivityFeedRepository activityFeed,
    IOvertimeService overtime,
    IPresence presence,
    IOpenMonths openMonths,
    IClock clock) : IWorkInsightsService
{
    public const int MinProjectWeeks = 4;
    public const int MaxProjectWeeks = 30;
    public const int SparkWeeks = 8;
    public const int ContributorWeeks = 10;
    public const int ContributorEntries = 40;
    public const int FocusDays = 14;
    public const int CostProjects = 8;
    public const int MaxTimelineEvents = 1000;

    private static readonly IReadOnlyList<string> TimelineKinds =
    [
        ActivityEventKinds.ProjectCreated,
        ActivityEventKinds.ProjectHold,
        ActivityEventKinds.ProjectResumed,
        ActivityEventKinds.ProjectCompleted,
        ActivityEventKinds.ProjectArchived,
        ActivityEventKinds.ProjectReopened,
        ActivityEventKinds.ProgressSet,
    ];

    public async Task<ProjectWorkResponse> ProjectWorkAsync(long projectId, ProjectWorkQuery query, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(cancellationToken);
        var project = await LoggedProjectAsync(actor, projectId, cancellationToken);
        var calendar = await CalendarAsync(cancellationToken);
        var today = clock.CompanyToday;
        var all = await entries.ListAsync(new WorkEntrySearch(ProjectId: projectId, Businesses: [project.DomainCode]), cancellationToken);
        var worked = all.Select(ToWorked).ToList();
        var overtimeById = await overtime.OvertimeOfAsync(all, cancellationToken);

        var end = project.CompletedAt is { } completedAt ? clock.ToCompanyDate(completedAt) : today;
        var weeks = Math.Clamp((int)Math.Ceiling((end.DayNumber - project.StartDate.DayNumber + 1) / 7.0), MinProjectWeeks, MaxProjectWeeks);

        var words = WordsOf(query.Search);
        var inRange = all.Where(e => Matches(e, query, words)).ToList();
        var rangeMinutes = inRange.Sum(e => e.Minutes);
        var pricer = actor.Has(PermissionCodes.FinancialView)
            ? await LabourPricer.LoadAsync(financeSources, projectFinance, inRange.Select(ToRow).ToList(), clock, cancellationToken)
            : null;
        // the break each person's days on the project carry: hours, so seen with them; its cost is in the labour cost
        var breaks = (await projectFinance.BreakSharesAsync(inRange.Select(e => new WorkEntryRow(e.Id, e.ProjectId, e.UserId, e.StartedAt, e.Minutes)).ToList(), cancellationToken))
            .Where(b => b.ProjectId == projectId)
            .ToList();

        var contributors = inRange
            .GroupBy(e => e.UserId)
            .Select(g =>
            {
                var minutes = g.Sum(e => e.Minutes);
                return new ProjectContributorResponse(
                    g.Key,
                    g.First().UserName,
                    g.Count(),
                    minutes,
                    g.Sum(e => overtimeById.GetValueOrDefault(e.Id)),
                    SharePct(minutes, rangeMinutes),
                    g.Max(e => e.StartedAt),
                    WorkStats.Weekly(worked.Where(w => w.UserId == g.Key), today, SparkWeeks, calendar.FirstDayOfWeek).Select(w => w.Minutes).ToList(),
                    pricer?.Price(g.Select(ToRow)),
                    g.Where(e => e.OutsideScope).Sum(e => e.Minutes),
                    breaks.Where(b => b.UserId == g.Key && g.Any(e => clock.ToCompanyDate(e.StartedAt) == b.Day)).Sum(b => b.Minutes));
            })
            .OrderByDescending(c => c.Minutes)
            .ToList();

        var last14 = WorkStats.Minutes(worked, today.AddDays(-13), today);
        return new ProjectWorkResponse(
            projectId,
            all.Sum(e => e.Minutes),
            all.Sum(e => overtimeById.GetValueOrDefault(e.Id)),
            all.Count,
            all.Select(e => e.UserId).Distinct().Count(),
            all.Count > 0 ? all.Max(e => e.StartedAt) : null,
            WorkStats.LevelOf(last14),
            last14,
            WorkStats.Minutes(worked, today.AddDays(-27), today.AddDays(-14)),
            ToWeeks(WorkStats.Weekly(worked, end, weeks, calendar.FirstDayOfWeek)),
            WorkStats.HourHeat(worked).Select(c => new HourCellResponse(c.Weekday, c.Hour, c.Minutes)).ToList(),
            contributors,
            all.Where(e => e.OutsideScope).Sum(e => e.Minutes));
    }

    public async Task<ProjectContributorDetailResponse> ContributorAsync(
        long projectId,
        long userId,
        ProjectWorkQuery query,
        CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(cancellationToken);
        var project = await LoggedProjectAsync(actor, projectId, cancellationToken);
        var calendar = await CalendarAsync(cancellationToken);
        var settings = await domainSettings.CurrentAsync(DomainCodes.Design, cancellationToken);
        var all = await entries.ListAsync(new WorkEntrySearch(ProjectId: projectId, Businesses: [project.DomainCode]), cancellationToken);
        var theirs = all.Where(e => e.UserId == userId).ToList();
        if (theirs.Count == 0)
        {
            throw new NotFoundException("This person has no work on the project.");
        }

        var words = WordsOf(query.Search);
        var matching = theirs.Where(e => Matches(e, query, words)).ToList();
        var minutes = matching.Sum(e => e.Minutes);
        var overtimeById = await overtime.OvertimeOfAsync(matching, cancellationToken);
        var open = await openMonths.CurrentAsync(cancellationToken);
        return new ProjectContributorDetailResponse(
            projectId,
            new WorkEntryPersonResponse(userId, theirs[0].UserName),
            minutes,
            matching.Sum(e => overtimeById.GetValueOrDefault(e.Id)),
            matching.Count,
            SharePct(minutes, all.Sum(e => e.Minutes)),
            ToWeeks(WorkStats.Weekly(matching.Select(ToWorked), clock.CompanyToday, ContributorWeeks, calendar.FirstDayOfWeek)),
            matching.OrderByDescending(e => e.StartedAt).Take(ContributorEntries)
                .Select(e => WorkEntryMapper.ToResponse(e, actor.UserId, settings, clock, overtimeById, open)).ToList());
    }

    public async Task<ProjectTimelineResponse> TimelineAsync(long projectId, CancellationToken cancellationToken = default)
    {
        var actor = (await ActorAsync(cancellationToken)).Require(PermissionCodes.WorkEntryViewAll);
        var project = await DesignProjectAsync(actor, projectId, cancellationToken);
        var end = project.CompletedAt is { } completedAt ? clock.ToCompanyDate(completedAt) : clock.CompanyToday;

        var parts = (await entries.ListAsync(new WorkEntrySearch(ProjectId: projectId), cancellationToken))
            .SelectMany(e => WorkStats.SplitByDay(clock.ToCompanyTime(e.StartedAt), e.Minutes).Select(d => (d.Day, d.Minutes, e.UserId, e.UserName)))
            .ToList();
        var projectMeetings = (await meetings.ListAsync(new MeetingSearch([DomainCodes.Design], MeetingRules.ViewerOf(actor), projectId), cancellationToken))
            .ToLookup(m => clock.ToCompanyDate(m.StartsAt));
        var byDay = parts.ToLookup(p => p.Day);

        var days = byDay.Select(g => g.Key)
            .Union(projectMeetings.Select(g => g.Key))
            .Order()
            .Select(day => new TimelineDayResponse(
                day,
                byDay[day].Sum(p => p.Minutes),
                byDay[day]
                    .GroupBy(p => p.UserId)
                    .Select(g => new TimelinePersonResponse(g.Key, g.First().UserName, g.Sum(p => p.Minutes)))
                    .OrderByDescending(p => p.Minutes)
                    .ToList(),
                projectMeetings[day].Select(m => new TimelineMeetingResponse(m.Id, m.Topic, m.StartsAt, m.EndsAt)).ToList()))
            .ToList();

        var (events, _) = await activityFeed.SearchAsync(
            new ActivityFeedSearch([DomainCodes.Design], false, TimelineKinds, [], false, projectId, null, null, 1, MaxTimelineEvents),
            cancellationToken);

        return new ProjectTimelineResponse(
            projectId,
            project.StartDate,
            end,
            days,
            events.OrderBy(e => e.OccurredAt).ThenBy(e => e.Id)
                .Select(e => new TimelineEventResponse(e.Kind, e.OccurredAt, e.ActorName, e.Kind == ActivityEventKinds.ProgressSet ? e.Amount : null))
                .ToList(),
            WorkStats.Gaps(byDay.Select(g => g.Key).ToHashSet(), project.StartDate, end)
                .Select(g => new TimelineGapResponse(g.From, g.To, g.Days))
                .ToList());
    }

    public async Task<IReadOnlyList<PersonWorkResponse>> PeopleAsync(PeopleWorkQuery query, CancellationToken cancellationToken = default)
    {
        var actor = (await ActorAsync(cancellationToken)).Require(PermissionCodes.WorkEntryViewAll);
        if (!actor.CanSee(DomainCodes.Design))
        {
            return [];
        }

        var words = query.Search?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
        var people = (await entries.DesignPeopleAsync(cancellationToken))
            .Where(p => query.TeamId is null || p.TeamId == query.TeamId)
            .Where(p => words.All(w => p.Name.Contains(w, StringComparison.OrdinalIgnoreCase)
                || p.Email.Contains(w, StringComparison.OrdinalIgnoreCase)
                || (p.Position?.Contains(w, StringComparison.OrdinalIgnoreCase) ?? false)))
            .ToList();

        var calendar = await CalendarAsync(cancellationToken);
        var today = clock.CompanyToday;
        var weekStart = WorkStats.WeekStartOf(today, calendar.FirstDayOfWeek);
        var quarterStart = WorkStats.QuarterStartOf(today);
        var focusFrom = today.AddDays(-(FocusDays - 1));
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var last30From = today.AddDays(-29);
        var money = actor.Has(PermissionCodes.FinancialView);

        // The all-time figures are counted by the database. The rows go back only as far as the page's windows (this
        // week and quarter, the sparkline, the focus, the last 30 days, this month), except for whoever sees the money:
        // labour cost is priced entry by entry, over all time. Hours count both businesses; a project is named, and priced,
        // only on one whose hours the caller sees.
        var since = new[] { weekStart.AddDays(-7 * (SparkWeeks - 1)), quarterStart, focusFrom, last30From, monthStart }.Min();
        var rows = (await entries.RowsAsync(
                new WorkEntrySearch(From: money ? null : clock.CompanyDayStartUtc(since), Businesses: DomainCodes.Businesses), cancellationToken))
            .ToLookup(r => r.UserId);
        IEnumerable<WorkRow> VisibleOf(long userId) => rows[userId].Where(r => actor.SeesHoursOf(r.ProjectDomain));
        var totals = await entries.PersonTotalsAsync(cancellationToken);
        var pricer = money
            ? await LabourPricer.LoadAsync(financeSources, projectFinance, people.SelectMany(p => VisibleOf(p.Id)).ToList(), clock, cancellationToken)
            : null;
        var rates = money
            ? (await projectFinance.PayRatesAsync(people.Select(p => p.Id).ToList(), cancellationToken))
                .GroupBy(r => r.UserId)
                .ToDictionary(g => g.Key, g => ProjectFinance.RateOn(g.OrderBy(r => r.EffectiveFrom).ToList(), today))
            : new Dictionary<long, ProjectFinance.PayRate>();

        // This month's overtime depends on each whole day, as everywhere else.
        var overtimeByEntry = await overtime.ByEntryAsync(
            people.SelectMany(p => rows[p.Id])
                .Where(r => clock.ToCompanyDate(r.StartedAt) >= monthStart)
                .Select(r => new LoggedWork(r.Id, r.UserId, r.StartedAt))
                .ToList(),
            cancellationToken);

        var worked = people.ToDictionary(p => p.Id, p => rows[p.Id].Select(ToWorked).ToList());
        var focusOf = people.ToDictionary(
            p => p.Id,
            p => VisibleOf(p.Id)
                .Where(r => clock.ToCompanyDate(r.StartedAt) >= focusFrom)
                .GroupBy(r => (r.ProjectId, r.ProjectDomain))
                .MaxBy(g => g.Sum(r => r.Minutes))?.Key);
        var titles = await entries.ProjectTitlesAsync(
            focusOf.Values.OfType<(long ProjectId, string)>().Select(f => f.ProjectId).Distinct().ToList(), cancellationToken);

        return people
            .Select(p =>
            {
                var mine = worked[p.Id];
                var focus = focusOf[p.Id];
                var total = totals.GetValueOrDefault(p.Id);
                return new PersonWorkResponse(
                    p.Id,
                    p.Name,
                    p.Email,
                    p.Position,
                    p.TeamName,
                    p.Role,
                    p.Status,
                    p.PhotoFileId,
                    presence.IsOnline(p.Id),
                    p.LastSeenAt,
                    WorkStats.Minutes(mine, weekStart, today),
                    WorkStats.Minutes(mine, quarterStart, today),
                    total?.Minutes ?? 0,
                    total?.Entries ?? 0,
                    total?.LastStartedAt,
                    focus is { } f ? new FocusProjectResponse(f.ProjectId, titles.GetValueOrDefault(f.ProjectId, ""), f.ProjectDomain) : null,
                    WorkStats.Weekly(mine, today, SparkWeeks, calendar.FirstDayOfWeek).Select(w => w.Minutes).ToList(),
                    WorkStats.Minutes(mine, last30From, today),
                    rows[p.Id].Sum(r => overtimeByEntry.GetValueOrDefault(r.Id)),
                    rates.TryGetValue(p.Id, out var rate) ? new CurrencyAmountResponse(rate.Currency, rate.HourlyCost) : null,
                    pricer?.Price(VisibleOf(p.Id)));
            })
            .OrderByDescending(p => p.WeekMinutes)
            .ThenBy(p => p.Name)
            .ToList();
    }

    public async Task<EmployeeLabourCostResponse> PersonCostAsync(long userId, CancellationToken cancellationToken = default)
    {
        var actor = (await ActorAsync(cancellationToken)).Require(PermissionCodes.FinancialView);
        var person = (await entries.PeopleAsync([userId], cancellationToken)).SingleOrDefault();
        if (person is null || !EmployeeRules.CanSee(actor, person.DomainCode))
        {
            throw new NotFoundException("Employee not found.");
        }

        // Someone moved to Execution keeps their Design work, and a hybrid works in both: what it cost and on which
        // projects is only for callers who see that business, and on sites their hours too.
        var rows = await entries.RowsAsync(
            new WorkEntrySearch(UserId: userId, Businesses: DomainCodes.Businesses.Where(actor.NamesWorkOn).ToList()), cancellationToken);
        var pricer = await LabourPricer.LoadAsync(financeSources, projectFinance, rows, clock, cancellationToken);
        var quarterStart = WorkStats.QuarterStartOf(clock.CompanyToday);
        var byProject = rows
            .GroupBy(r => (r.ProjectId, r.ProjectDomain))
            .Select(g => (g.Key.ProjectId, g.Key.ProjectDomain, Cost: pricer.Price(g)))
            .Where(x => x.Cost.Usd > 0 || x.Cost.Unconverted.Count > 0)
            .OrderByDescending(x => x.Cost.Usd)
            .Take(CostProjects)
            .ToList();
        var cards = await entries.ProjectCardsAsync(byProject.Select(x => x.ProjectId).ToList(), cancellationToken);
        var rates = await projectFinance.PayRatesAsync([userId], cancellationToken);
        var rate = rates.Count > 0 ? ProjectFinance.RateOn(rates, clock.CompanyToday) : null;

        return new EmployeeLabourCostResponse(
            userId,
            rows.Count,
            pricer.Price(rows.Where(r => clock.ToCompanyDate(r.StartedAt) >= quarterStart)),
            pricer.Price(rows),
            byProject.Select(x => cards.TryGetValue(x.ProjectId, out var card)
                    ? new ProjectLabourCostResponse(x.ProjectId, card.Title, card.Icon, card.Tint, x.Cost, x.ProjectDomain)
                    : new ProjectLabourCostResponse(x.ProjectId, string.Empty, null, null, x.Cost, x.ProjectDomain))
                .ToList(),
            rate is null ? null : new CurrencyAmountResponse(rate.Currency, rate.HourlyCost));
    }

    public async Task<IReadOnlyList<TimelineEntryResponse>> TimelineEntriesAsync(
        long projectId,
        TimelineEntriesQuery query,
        CancellationToken cancellationToken = default)
    {
        var actor = (await ActorAsync(cancellationToken)).Require(PermissionCodes.WorkEntryViewAll);
        await DesignProjectAsync(actor, projectId, cancellationToken);

        var views = await entries.ListAsync(
            new WorkEntrySearch(ProjectId: projectId, From: clock.CompanyDayStartUtc(query.From), To: clock.CompanyDayStartUtc(query.To.AddDays(1))),
            cancellationToken);
        var teams = (await entries.PeopleAsync(views.Select(v => v.UserId).Distinct().ToList(), cancellationToken))
            .ToDictionary(p => p.Id, p => p.TeamName);

        return views
            .OrderBy(v => v.StartedAt).ThenBy(v => v.EndedAt).ThenBy(v => v.UserId).ThenBy(v => v.Id)
            .Select(v => new TimelineEntryResponse(
                v.Id, v.UserId, v.UserName, teams.GetValueOrDefault(v.UserId), v.StartedAt, v.EndedAt, v.Minutes, v.Description))
            .ToList();
    }

    public async Task<ProjectCostTimelineResponse> CostTimelineAsync(long projectId, CancellationToken cancellationToken = default)
    {
        var actor = (await ActorAsync(cancellationToken)).Require(PermissionCodes.FinancialView);
        var project = await VisibleProjectAsync(actor, projectId, cancellationToken);
        var calendar = await CalendarAsync(cancellationToken);
        var weeks = await projectFinance.CashByWeekAsync(
            project, clock.ToCompanyDate(project.FinalizedAt ?? clock.UtcNow), calendar.FirstDayOfWeek, cancellationToken);

        return new ProjectCostTimelineResponse(
            weeks.Select(w => new CostWeekResponse(w.WeekStart, w.MinutesInWeek, w.LabourInWeek, w.SpentInWeek, w.Spent, w.Received)).ToList(),
            PaymentRules.BaseCurrency);
    }

    private Task<UserAccess> ActorAsync(CancellationToken cancellationToken) => permissions.GetAccessAsync(currentUser.Id, cancellationToken);

    private async Task<CompanyCalendar> CalendarAsync(CancellationToken cancellationToken)
        => CompanyCalendar.Of(await company.GetSettingsAsync(cancellationToken: cancellationToken));

    private async Task<Project> VisibleProjectAsync(UserAccess actor, long projectId, CancellationToken cancellationToken)
        => await projects.GetAsync(projectId, cancellationToken) is { } project && actor.CanSee(project.DomainCode)
            ? project
            : throw new NotFoundException("Project not found.");

    /// <summary>A project of either business whose logged hours the caller sees.</summary>
    private async Task<Project> LoggedProjectAsync(UserAccess actor, long projectId, CancellationToken cancellationToken)
    {
        var project = await VisibleProjectAsync(actor, projectId, cancellationToken);
        return actor.SeesHoursOf(project.DomainCode)
            ? project
            : throw new ForbiddenException(ErrorCodes.Forbidden, "You don't have permission to see the hours on this project.");
    }

    private async Task<Project> DesignProjectAsync(UserAccess actor, long projectId, CancellationToken cancellationToken)
    {
        var project = await VisibleProjectAsync(actor, projectId, cancellationToken);
        return project.DomainCode == DomainCodes.Design
            ? project
            : throw new BusinessRuleException(ErrorCodes.NotForThisDomain, "Only Design projects have this timeline. A site's shows its work types.");
    }

    private static string[] WordsOf(string? search) => search?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];

    /// <summary>Started within the query's days, with every word of its search in the description.</summary>
    private bool Matches(WorkEntryView e, ProjectWorkQuery query, string[] words)
    {
        var day = clock.ToCompanyDate(e.StartedAt);
        return (query.From is null || day >= query.From)
            && (query.To is null || day <= query.To)
            && words.All(w => e.Description.Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    private WorkStats.Worked ToWorked(WorkEntryView e) => new(e.Id, e.UserId, e.ProjectId, clock.ToCompanyTime(e.StartedAt), e.Minutes);

    private WorkStats.Worked ToWorked(WorkRow r) => new(r.Id, r.UserId, r.ProjectId, clock.ToCompanyTime(r.StartedAt), r.Minutes);

    private static WorkRow ToRow(WorkEntryView e)
        => new(e.Id, e.UserId, e.ProjectId, e.StartedAt, e.EndedAt, e.Minutes, e.CreatedAt, e.ProjectDomain);

    private static int SharePct(int minutes, int total) => total > 0 ? (int)Math.Round(minutes * 100m / total, MidpointRounding.AwayFromZero) : 0;

    private static IReadOnlyList<WeekTotalResponse> ToWeeks(IReadOnlyList<WorkStats.WeekTotal> weeks)
        => weeks.Select(w => new WeekTotalResponse(w.WeekStart, w.Minutes, w.Entries)).ToList();
}
