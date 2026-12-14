using ID_Indetails.api.Business.Billing;
using ID_Indetails.api.Business.Finance;
using ID_Indetails.api.Business.Labour;
using ID_Indetails.api.Business.Projects;
using ID_Indetails.api.Business.WorkEntries;
using ID_Indetails.api.Business.WorkingTime;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Finance.Abstraction;
using ID_Indetails.api.Repositories.Payroll.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Finance.Abstraction;
using ID_Indetails.api.Services.Payroll.Abstraction;
using Cost = ID_Indetails.api.Business.Finance.ProjectFinance.CostItem;

namespace ID_Indetails.api.Services.Finance.Implementation;

public sealed class ProjectFinanceService(
    IProjectFinanceRepository sources,
    IPayrollRepository payroll,
    IPayrollInputs payrollInputs,
    IClock clock) : IProjectFinanceService
{
    private sealed record Loaded(
        ExchangeRateTable Rates,
        ILookup<long, WorkEntryRow> Entries,
        IReadOnlyList<ProjectFinance.PayRate> PayRates,
        IReadOnlyDictionary<long, PaidOvertime> Overtime,
        ILookup<long, BreakCost> Breaks,
        ILookup<long, ExpenseRow> Expenses,
        ILookup<long, SiteExpenseRow> SiteExpenses,
        ILookup<long, GroundLabourRow> Ground,
        IReadOnlyDictionary<long, (decimal Received, decimal Tva)> Received,
        IReadOnlyDictionary<long, (decimal ToPocket, decimal FromPocket)> Pocket,
        IReadOnlyDictionary<long, decimal> Untaxed);

    public async Task<ProjectFinancials> GetAsync(Project project, CancellationToken cancellationToken = default)
        => (await GetAsync([project], cancellationToken))[project.Id];

    public async Task<IReadOnlyDictionary<long, ProjectFinancials>> GetAsync(
        IReadOnlyCollection<Project> projects,
        CancellationToken cancellationToken = default)
    {
        var loaded = await LoadAsync(projects, cancellationToken);
        return projects.ToDictionary(p => p.Id, p => Calculate(p, loaded));
    }

    public async Task<IReadOnlyDictionary<long, ProjectCostHistory>> CostHistoryAsync(
        IReadOnlyCollection<Project> projects,
        CancellationToken cancellationToken = default)
    {
        var loaded = await LoadAsync(projects, cancellationToken);
        return projects.ToDictionary(p => p.Id, p =>
        {
            var entries = loaded.Entries[p.Id].ToList();
            var (items, _) = CostItems(entries, loaded.PayRates, loaded.Overtime, loaded.Breaks[p.Id].Select(b => b.Cost), loaded.Expenses[p.Id], loaded.SiteExpenses[p.Id], loaded.Ground[p.Id]);
            return new ProjectCostHistory(
                Calculate(p, loaded),
                ProjectFinance.DatedUsd(items, loaded.Rates),
                ProjectFinance.Unconvertible(items, loaded.Rates),
                entries.Select(e => new WorkDay(e.UserId, clock.ToCompanyDate(e.StartedAt), e.Minutes)).ToList());
        });
    }

    public async Task<IReadOnlyList<DepartmentLabour>> LabourByDepartmentAsync(Project project, CancellationToken cancellationToken = default)
    {
        var loaded = await LoadAsync([project], cancellationToken);
        return DepartmentLabourOf(project.Id, loaded, await CalendarsOfAsync(loaded, cancellationToken));
    }

    public async Task<IReadOnlyDictionary<long, IReadOnlyList<DepartmentLabour>>> DepartmentLabourAsync(
        IReadOnlyCollection<Project> projects,
        CancellationToken cancellationToken = default)
    {
        if (projects.Count == 0)
        {
            return new Dictionary<long, IReadOnlyList<DepartmentLabour>>();
        }

        var loaded = await LoadAsync(projects, cancellationToken);
        var calendars = await CalendarsOfAsync(loaded, cancellationToken);
        return projects.ToDictionary(p => p.Id, p => DepartmentLabourOf(p.Id, loaded, calendars));
    }

    /// <summary>The calendars of everyone with a pay rate, for the month rate the department screens show.</summary>
    private Task<IReadOnlyDictionary<long, PersonCalendar>> CalendarsOfAsync(Loaded loaded, CancellationToken cancellationToken)
        => payrollInputs.CalendarsAsync(loaded.PayRates.Select(r => r.UserId).Distinct().ToList(), cancellationToken);

    private IReadOnlyList<DepartmentLabour> DepartmentLabourOf(long projectId, Loaded loaded, IReadOnlyDictionary<long, PersonCalendar> calendars)
    {
        var entries = loaded.Entries[projectId].ToList();

        var costs = entries.Select(e =>
        {
            var day = clock.ToCompanyDate(e.StartedAt);
            var (items, _) = ProjectFinance.PriceLabour([PaidOvertime.Of(e.UserId, day, e.Minutes, loaded.Overtime.GetValueOrDefault(e.Id))], loaded.PayRates);
            return (e.TeamId, e.UserId, Day: day, e.Minutes, Items: items, e.OutsideScope);
        }).ToList();

        // a paid break counts in the department that day's hours were logged in, and never as outside the scope
        var teamOn = costs.GroupBy(c => (c.UserId, c.Day)).ToDictionary(g => g.Key, g => g.First().TeamId);
        costs.AddRange(loaded.Breaks[projectId].Select(b =>
            (teamOn.GetValueOrDefault((b.UserId, b.Cost.Day)), b.UserId, b.Cost.Day, Minutes: 0, Items: (IReadOnlyList<Cost>)[b.Cost], OutsideScope: false)));

        var rates = loaded.PayRates.GroupBy(r => r.UserId).ToDictionary(g => g.Key, g => g.OrderBy(r => r.EffectiveFrom).ToList());
        // the month's blended rate: a month with a pay change shows the rate its days were paid at together
        decimal? RateIn(long userId, DateOnly month)
            => rates.TryGetValue(userId, out var history) && calendars.TryGetValue(userId, out var calendar)
                && ProjectFinance.MonthRate(history, month, calendar) is { } rate
                ? loaded.Rates.ToUsd(rate.HourlyCost, rate.Currency, month)
                : null;

        return costs
            .GroupBy(c => (c.TeamId, c.UserId, Month: new DateOnly(c.Day.Year, c.Day.Month, 1)))
            .Select(g =>
            {
                var items = g.SelectMany(c => c.Items).Select(i => (Item: i, Usd: loaded.Rates.ToUsd(i.Amount, i.Currency, i.Day))).ToList();
                var outside = g.Where(c => c.OutsideScope).ToList();
                return new DepartmentLabour(
                    g.Key.TeamId,
                    g.Key.UserId,
                    g.Key.Month,
                    g.Sum(c => c.Minutes),
                    items.Sum(i => i.Usd ?? 0),
                    RateIn(g.Key.UserId, g.Key.Month),
                    items.Where(i => i.Usd is null)
                        .GroupBy(i => i.Item.Currency.ToUpperInvariant())
                        .Select(u => new ProjectFinance.UnconvertedCost(CostSource.Labour, u.Key, u.Sum(i => i.Item.Amount)))
                        .ToList(),
                    outside.Sum(c => c.Minutes),
                    outside.SelectMany(c => c.Items).Sum(i => loaded.Rates.ToUsd(i.Amount, i.Currency, i.Day) ?? 0));
            })
            .ToList();
    }

    private async Task<Loaded> LoadAsync(IReadOnlyCollection<Project> projects, CancellationToken cancellationToken)
    {
        var ids = projects.Select(p => p.Id).ToList();
        var entries = await sources.WorkEntriesAsync(ids, cancellationToken);
        var payRates = await PayRatesAsync(entries.Select(e => e.UserId).Distinct().ToList(), cancellationToken);

        return new Loaded(
            new ExchangeRateTable(await sources.ExchangeRatesAsync(cancellationToken)),
            entries.ToLookup(e => e.ProjectId),
            payRates,
            await PaidOvertimeAsync(entries, payRates, cancellationToken),
            (await PaidBreaksAsync(entries, payRates, cancellationToken)).ToLookup(b => b.ProjectId),
            (await sources.ExpensesAsync(ids, cancellationToken)).ToLookup(x => x.ProjectId),
            (await sources.SiteExpensesAsync(ids, cancellationToken)).ToLookup(e => e.ProjectId),
            (await GroundLabourAsync(ids, cancellationToken)).ToLookup(d => d.ProjectId),
            await sources.ReceivedAsync(ids, cancellationToken),
            await sources.PocketAsync(ids, cancellationToken),
            await sources.UntaxedVosAsync(ids, cancellationToken));
    }

    private ProjectFinancials Calculate(Project project, Loaded loaded)
        => Calculate(
            project,
            loaded.Entries[project.Id].ToList(),
            loaded.PayRates,
            loaded.Overtime,
            loaded.Breaks[project.Id].Select(b => b.Cost),
            loaded.Expenses[project.Id],
            loaded.SiteExpenses[project.Id].ToList(),
            loaded.Ground[project.Id],
            loaded.Received.GetValueOrDefault(project.Id),
            loaded.Pocket.GetValueOrDefault(project.Id),
            loaded.Untaxed.GetValueOrDefault(project.Id),
            loaded.Rates);

    public async Task<IReadOnlyList<ProjectFinance.CashWeek>> CashByWeekAsync(
        Project project,
        DateOnly to,
        DayOfWeek weekStart = DayOfWeek.Monday,
        CancellationToken cancellationToken = default)
    {
        long[] ids = [project.Id];
        var rates = new ExchangeRateTable(await sources.ExchangeRatesAsync(cancellationToken));
        var entries = await sources.WorkEntriesAsync(ids, cancellationToken);
        var payRates = await PayRatesAsync(entries.Select(e => e.UserId).Distinct().ToList(), cancellationToken);
        var breaks =(await PaidBreaksAsync(entries, payRates, cancellationToken)).Where(b => b.ProjectId == project.Id).Select(b => b.Cost);
        var (items, _) = CostItems(
            entries,
            payRates,
            await PaidOvertimeAsync(entries, payRates, cancellationToken),
            breaks,
            await sources.ExpensesAsync(ids, cancellationToken),
            await sources.SiteExpensesAsync(ids, cancellationToken),
            await GroundLabourAsync(ids, cancellationToken));
        var payments = await sources.PaymentsAsync(project.Id, cancellationToken);
        // pocket money counts as cash on the day it moved: a payout in, a contribution out
        var pocket = await sources.PocketMovesAsync(project.Id, cancellationToken);

        return ProjectFinance.CashByWeek(
            items,
            payments.Select(p => (p.ReceivedOn, p.AmountUsd)).Concat(pocket.Select(m => (clock.ToCompanyDate(m.At), m.AmountUsd))),
            entries.Select(e => (clock.ToCompanyDate(e.StartedAt), e.Minutes)),
            rates,
            project.StartDate,
            to,
            weekStart);
    }

    public async Task<IReadOnlyList<ProjectFinance.PayRate>> PayRatesAsync(
        IReadOnlyCollection<long> userIds,
        CancellationToken cancellationToken = default)
    {
        var history = (await sources.PayHistoryAsync(userIds, cancellationToken)).ToLookup(p => p.UserId);
        if (history.Count == 0)
        {
            return [];
        }

        var ids = history.Select(g => g.Key).ToList();
        var calendars = await payrollInputs.CalendarsAsync(ids, cancellationToken);
        var roles = await payrollInputs.RoleHistoriesAsync(ids, cancellationToken);
        return history.SelectMany(g => ProjectFinance.RatesOf(g, calendars[g.Key], clock.CompanyToday, roles[g.Key])).ToList();
    }

    public async Task<IReadOnlyList<BreakCost>> PaidBreaksAsync(
        IReadOnlyCollection<WorkEntryRow> work,
        IReadOnlyList<ProjectFinance.PayRate> payRates,
        CancellationToken cancellationToken = default)
    {
        var priced = payRates.Select(r => r.UserId).ToHashSet();
        var shares = await SharesAsync(work.Where(e => priced.Contains(e.UserId)).ToList(), cancellationToken);
        var rates = payRates.ToLookup(r => r.UserId);
        return shares
            .SelectMany(s => PaidBreaks.Price(s.Shares, rates[s.UserId].ToList()).Select(p => new BreakCost(s.UserId, p.ProjectId, p.Cost)))
            .ToList();
    }

    public async Task<IReadOnlyList<BreakShare>> BreakSharesAsync(IReadOnlyCollection<WorkEntryRow> work, CancellationToken cancellationToken = default)
        => (await SharesAsync(work.ToList(), cancellationToken))
            .SelectMany(s => s.Shares.Select(x => new BreakShare(s.UserId, x.ProjectId, x.Day, (int)x.Minutes)))
            .ToList();

    /// <summary>Each person's break shares on the days of the given work, from all their work of those days.</summary>
    private async Task<IReadOnlyList<(long UserId, IReadOnlyList<PaidBreaks.Share> Shares)>> SharesAsync(
        IReadOnlyList<WorkEntryRow> theirs, CancellationToken cancellationToken)
    {
        if (theirs.Count == 0)
        {
            return [];
        }

        var userIds = theirs.Select(e => e.UserId).Distinct().ToList();
        var workedDays = theirs.Select(e => (e.UserId, Day: clock.ToCompanyDate(e.StartedAt))).ToHashSet();
        var allWork = (await payroll.WorkAsync(userIds, theirs.Min(e => e.StartedAt).AddDays(-1), theirs.Max(e => e.StartedAt).AddDays(1), cancellationToken))
            .ToLookup(e => e.UserId);
        var calendars = await payrollInputs.CalendarsAsync(userIds, cancellationToken);

        var result = new List<(long, IReadOnlyList<PaidBreaks.Share>)>();
        foreach (var userId in userIds)
        {
            var days = allWork[userId]
                .Select(e => (Entry: e, Local: clock.ToCompanyTime(e.StartedAt)))
                .Select(x => new PaidBreaks.Work(x.Entry.Id, x.Entry.ProjectId, DateOnly.FromDateTime(x.Local), (int)x.Local.TimeOfDay.TotalMinutes, x.Entry.Minutes, x.Entry.TimeOffOvertime))
                .ToList();
            result.Add((userId, PaidBreaks.Allocate(days, calendars[userId]).Where(s => workedDays.Contains((userId, s.Day))).ToList()));
        }

        return result;
    }

    public async Task<IReadOnlyDictionary<long, PaidOvertime>> PaidOvertimeAsync(
        IReadOnlyCollection<WorkEntryRow> work,
        IReadOnlyList<ProjectFinance.PayRate> payRates,
        CancellationToken cancellationToken = default)
    {
        var priced = payRates.Select(r => r.UserId).ToHashSet();
        var theirs = work.Where(e => priced.Contains(e.UserId)).ToList();
        if (theirs.Count == 0)
        {
            return new Dictionary<long, PaidOvertime>();
        }

        var people = await payroll.UsersAsync(theirs.Select(e => e.UserId).Distinct().ToList(), cancellationToken);
        var months = theirs.Select(e => WorkStats.MonthStartOf(clock.ToCompanyDate(e.StartedAt))).Distinct().ToList();
        var company = new PersonCalendar(await payrollInputs.PoliciesAsync(cancellationToken), []);

        return (await payrollInputs.EntrySplitsAsync(people, months, cancellationToken))
            .Where(s => s.Value.PaidOvertime > 0)
            .ToDictionary(s => s.Key, s => new PaidOvertime(s.Value.PaidOvertime, company.PolicyOn(s.Value.Work.Day).OvertimeMultiplier));
    }

    /// <summary>
    /// Every cost of a project on its day, in its own currency; worked time is priced at each person's rate, the part
    /// paid as overtime at their overtime rate × the multiplier, and their paid breaks are added as labour.
    /// </summary>
    /// <summary>Ground labour by day: the days reported one by one, and each week reported as one sum spread over its days.</summary>
    private async Task<IReadOnlyList<GroundLabourRow>> GroundLabourAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken)
    {
        var lumpSums = (await sources.LabourLumpSumsAsync(ids, cancellationToken))
            .SelectMany(w => LabourRules.SpreadLumpSum(w.WeekStart, w.LumpSum).Select(d => new GroundLabourRow(w.ProjectId, d.Date, d.Cost)));
        return [.. await sources.GroundLabourAsync(ids, cancellationToken), .. lumpSums];
    }

    private (IReadOnlyList<Cost> Items, int UnpricedMinutes) CostItems(
        IEnumerable<WorkEntryRow> entries,
        IReadOnlyList<ProjectFinance.PayRate> payRates,
        IReadOnlyDictionary<long, PaidOvertime> overtime,
        IEnumerable<Cost> breaks,
        IEnumerable<ExpenseRow> expenses,
        IEnumerable<SiteExpenseRow> siteExpenses,
        IEnumerable<GroundLabourRow> ground)
    {
        var (labour, unpricedMinutes) = ProjectFinance.PriceLabour(
            entries.Select(e => PaidOvertime.Of(e.UserId, clock.ToCompanyDate(e.StartedAt), e.Minutes, overtime.GetValueOrDefault(e.Id))),
            payRates);

        var items = labour
            .Concat(breaks)
            .Concat(expenses.Select(x => new Cost(CostSource.Expenses, x.Currency, x.Amount, x.SpentOn)))
            .Concat(siteExpenses.Select(e => new Cost(CostSource.SiteExpense, e.Currency, e.Total, e.SpentOn)))
            // Ground labour is recorded without a currency: daily pay is in USD.
            .Concat(ground.Select(d => new Cost(CostSource.GroundLabour, PaymentRules.BaseCurrency, d.Cost, d.WorkDate)))
            .ToList();

        return (items, unpricedMinutes);
    }

    private ProjectFinancials Calculate(
        Project project,
        IReadOnlyList<WorkEntryRow> entries,
        IReadOnlyList<ProjectFinance.PayRate> payRates,
        IReadOnlyDictionary<long, PaidOvertime> overtime,
        IEnumerable<Cost> breaks,
        IEnumerable<ExpenseRow> expenses,
        IReadOnlyList<SiteExpenseRow> siteExpenses,
        IEnumerable<GroundLabourRow> ground,
        (decimal Gross, decimal Tva) received,
        (decimal ToPocket, decimal FromPocket) pocket,
        decimal untaxed,
        ExchangeRateTable rates)
    {
        var (items, unpricedMinutes) = CostItems(entries, payRates, overtime, breaks, expenses, siteExpenses, ground);
        var costs = ProjectFinance.ToUsd(items, rates);

        var isExecution = project.DomainCode == DomainCodes.Execution;
        var revenue = project.Revenue;
        // a Design VO the super admin took the TVA off is in the price without it
        var revenueWithTva = Tva.Gross(revenue, project.TvaRate, untaxed);
        var revenueTva = revenueWithTva - revenue;
        decimal? supervision = null;

        if (isExecution)
        {
            // Open Execution projects are priced live from the agreed BOQs; finalising freezes the agreed amount into Revenue.
            var price = ExecutionPricing.PriceOf(project.ProjectFee ?? 0, project.PermitsPrice ?? 0, project.SupervisionRate ?? 0, project.TvaRate);
            supervision = price.Supervision;
            revenueWithTva = price.Gross;
            revenueTva = price.Tva;
            if (project.RevenueLockedAt is null)
            {
                revenue = price.Net;
            }
        }

        var labourMinutes = entries.Sum(e => e.Minutes);
        var summary = ProjectFinance.Summarise(
            new ProjectFinance.Facts(
                project.BillingType == BillingType.Client,
                project.Status is ProjectStatus.Completed or ProjectStatus.Archived,
                project.ProgressPct,
                revenue,
                labourMinutes,
                pocket.FromPocket - pocket.ToPocket),
            costs);

        return new ProjectFinancials(
            summary,
            costs,
            labourMinutes,
            unpricedMinutes,
            received.Gross,
            isExecution ? received.Gross - received.Tva - costs.Total - pocket.ToPocket + pocket.FromPocket : null,
            pocket.ToPocket,
            pocket.FromPocket,
            received.Tva,
            supervision,
            revenueWithTva,
            revenueTva,
            isExecution ? 0 : untaxed);
    }
}
