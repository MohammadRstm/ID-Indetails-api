using ID_Indetails.api.Business.Reports;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Finance;
using ID_Indetails.api.DTO.Request.Reports;
using ID_Indetails.api.DTO.Response.Company;
using ID_Indetails.api.DTO.Response.Finance;
using ID_Indetails.api.DTO.Response.Reports;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Repositories.Activity.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Company.Abstraction;
using ID_Indetails.api.Services.Documents.Abstraction;
using ID_Indetails.api.Services.Documents.Implementation;
using ID_Indetails.api.Services.MoneySummaries.Abstraction;
using ID_Indetails.api.Services.Reports.Abstraction;

namespace ID_Indetails.api.Services.Reports.Implementation;

/// <summary>
/// Gathers the monthly report from what the app already counts: the company overview (this month, the one before, the
/// year so far and up to 13 months of trend), each business's money and projects, Design's billing and hours. The one
/// new figure is what progress earned (<see cref="MonthlyReportRules.Earned"/>). Each source checks its own permission.
/// </summary>
public sealed class MonthlyReportService(
    ICompanyOverviewService overview,
    IDomainFinanceService finance,
    IUtilizationService utilization,
    IActivityEventRepository activity,
    IDocumentService documents,
    IClock clock) : IMonthlyReportService
{
    public const int MinYear = 2000;
    private const int TrendMonths = 13;
    private const int EarnedMonths = 6;
    private const int TopProjects = 10;
    private const int TopPeople = 5;
    private static readonly (string Code, string Name)[] Domains = [(DomainCodes.Design, "Design"), (DomainCodes.Execution, "Execution")];

    public async Task<PdfFile> PdfAsync(DateOnly month, CancellationToken cancellationToken = default)
    {
        var today = clock.CompanyToday;
        var thisMonth = new DateOnly(today.Year, today.Month, 1);
        if (month.Day != 1 || month > thisMonth || month.Year < MinYear)
        {
            throw new RequestValidationException(ErrorCodes.ValidationFailed, "month", $"Choose the first day of a month from {MinYear} to this month.");
        }

        var report = await GatherAsync(month, today, cancellationToken);
        var letterhead = await documents.LetterheadAsync(cancellationToken);
        return new PdfFile(MonthlyReportPdf.Render(report, letterhead), $"monthly-report-{month:yyyy-MM}.pdf");
    }

    private async Task<MonthlyReport> GatherAsync(DateOnly month, DateOnly today, CancellationToken cancellationToken)
    {
        var inProgress = month.Year == today.Year && month.Month == today.Month;
        var end = inProgress ? today : month.AddMonths(1).AddDays(-1);
        var before = month.AddMonths(-1);

        var now = await overview.GetAsync(month, end, cancellationToken);
        var previous = await overview.GetAsync(before, month.AddDays(-1), cancellationToken);
        var year = await overview.GetAsync(new DateOnly(month.Year, 1, 1), end, cancellationToken);
        var trend = (await overview.YearAsync(month.Year - 1, cancellationToken))
            .Concat(await overview.YearAsync(month.Year, cancellationToken))
            .Where(m => m.Month <= month)
            .TakeLast(TrendMonths)
            .ToList();

        var period = new FinancePeriodQuery { From = month, To = end };
        var projects = new List<ReportProject>();
        var values = new List<(long ProjectId, string Domain, decimal Value)>();
        FinanceOverviewResponse? design = null;
        var overdue = new List<MoneyAttentionResponse>();
        foreach (var (code, name) in Domains)
        {
            var money = await finance.OverviewAsync(code, new FinanceOverviewQuery { From = month, To = end }, cancellationToken);
            design ??= code == DomainCodes.Design ? money : null;
            overdue.AddRange(money.Attention.Where(a => a.Kind == MoneyAttentionKind.OverdueInvoice));

            var periods = await finance.ProjectPeriodsAsync(code, [period], cancellationToken);
            projects.AddRange(periods.Projects
                .Select(p => (Project: p, Money: p.Periods[0]))
                .Where(p => p.Money.Received != 0 || p.Money.Cost.Total != 0)
                .Select(p => new ReportProject(p.Project.Title, name, p.Money.Received, p.Money.Cost.Total, p.Money.Profit)));

            values.AddRange((await finance.ProjectsAsync(code, cancellationToken)).Projects
                .Where(p => p.BillingType == BillingType.Client)
                .Select(p => (p.ProjectId, code, p.Revenue)));
        }

        var earned = await EarnedAsync(values, trend.TakeLast(EarnedMonths).Select(m => m.Month).ToList(), end, cancellationToken);
        var hours = await HoursAsync(month, cancellationToken);
        var costs = await finance.CostsAsync(DomainCodes.Design, period, cancellationToken);

        var businesses = Domains
            .Select(d => (d.Name, Now: now.Domains.FirstOrDefault(x => x.Domain == d.Code), Before: previous.Domains.FirstOrDefault(x => x.Domain == d.Code), d.Code))
            .Where(d => d.Now is not null)
            .Select(d => new ReportBusiness(d.Name, d.Now!, d.Before, earned.ByDomain.GetValueOrDefault(d.Code)))
            .ToList();
        var shown = projects.OrderByDescending(p => p.Profit).Take(TopProjects)
            .Concat(projects.Where(p => p.Profit < 0).OrderBy(p => p.Profit).Take(TopProjects))
            .DistinctBy(p => (p.Title, p.Business))
            .OrderByDescending(p => p.Profit)
            .ToList();
        var mostOverdue = overdue.OrderByDescending(a => a.DaysOverdue ?? 0).ToList();
        var billing = design!.Billing;
        var lead = businesses.OrderByDescending(b => b.Now.Revenue).FirstOrDefault();
        var invoicedThisMonth = billing.Monthly.FirstOrDefault(m => m.Month == month)?.Invoiced ?? 0;

        var facts = new MonthlyFacts(
            month, now.Revenue, previous.Revenue, now.NetProfit, previous.NetProfit,
            trend.Sum(m => m.Revenue), trend.Sum(m => m.NetProfit),
            lead?.Name, lead is null || now.Revenue == 0 ? 0 : lead.Now.Revenue / now.Revenue, lead?.Now.Margin, lead?.Before?.Margin,
            earned.ByMonth.LastOrDefault().Earned,
            businesses.FirstOrDefault(b => b.Name == "Design")?.Now.Revenue ?? 0, invoicedThisMonth,
            billing.Position.Outstanding, billing.Position.Overdue, billing.Position.OverdueCount, billing.Position.OldestOverdueDays,
            mostOverdue.Select(a => a.ProjectTitle).Distinct().ToList(), billing.Position.NotYetInvoiced,
            hours?.Total.LoggedMinutes ?? 0, hours?.Total.ExpectedMinutes ?? 0, hours?.Total.OvertimeMinutes ?? 0,
            year.Revenue, year.NetProfit,
            trend.Where(m => m.Month.Year == month.Year && m.NetProfit < 0).Select(m => m.Month).ToList(),
            projects.Count(p => p.Profit < 0), now.Overhead, HasUnconverted(now));

        return new MonthlyReport(
            month, inProgress, today, now, previous, year, trend, businesses,
            earned.ByMonth.Select(m => new ReportEarned(m.Month, trend.First(t => t.Month == m.Month).Revenue, m.Earned)).ToList(),
            shown, billing, mostOverdue, hours, costs.LabourByPerson.Take(TopPeople).ToList(),
            MonthlyReportRules.Insights(facts), MonthlyReportRules.Watch(facts));
    }

    /// <summary>What client projects' progress earned in each month, and in the last one by business.</summary>
    private async Task<(IReadOnlyList<(DateOnly Month, decimal Earned)> ByMonth, IReadOnlyDictionary<string, decimal> ByDomain)> EarnedAsync(
        IReadOnlyList<(long ProjectId, string Domain, decimal Value)> values, IReadOnlyList<DateOnly> months, DateOnly end, CancellationToken cancellationToken)
    {
        if (values.Count == 0 || months.Count == 0)
        {
            return (months.Select(m => (m, 0m)).ToList(), new Dictionary<string, decimal>());
        }

        var points = (await activity.ProgressAsync(values.Select(v => v.ProjectId).ToList(), clock.CompanyDayStartUtc(end.AddDays(1)), cancellationToken))
            .ToLookup(p => p.ProjectId, p => (p.At, p.Percent));
        decimal EarnedIn(long projectId, decimal value, DateOnly from, DateOnly to)
        {
            var mine = points[projectId].ToList();
            return MonthlyReportRules.Earned(value,
                MonthlyReportRules.ProgressAt(mine, clock.CompanyDayStartUtc(from)),
                MonthlyReportRules.ProgressAt(mine, clock.CompanyDayStartUtc(to.AddDays(1))));
        }

        var byMonth = months
            .Select(m => (m, values.Sum(v => EarnedIn(v.ProjectId, v.Value, m, m == months[^1] ? end : m.AddMonths(1).AddDays(-1)))))
            .ToList();
        var last = months[^1];
        var byDomain = values.GroupBy(v => v.Domain).ToDictionary(g => g.Key, g => g.Sum(v => EarnedIn(v.ProjectId, v.Value, last, end)));
        return (byMonth, byDomain);
    }

    /// <summary>Design's hours for the month; none when there is nothing to count.</summary>
    private async Task<UtilizationResponse?> HoursAsync(DateOnly month, CancellationToken cancellationToken)
    {
        try
        {
            return await utilization.MonthAsync(new UtilizationQuery { Month = month }, cancellationToken);
        }
        catch (NotFoundException)
        {
            return null;
        }
    }

    private static bool HasUnconverted(CompanyOverviewResponse o)
        => o.UnconvertedOverhead.Count + o.UnconvertedOneOffExpenses.Count + o.UnconvertedFixedSalaries.Count + o.UnconvertedPaidLeave.Count
            + o.UnconvertedOvertimePremium.Count + o.UnconvertedAdvanceWriteOffs.Count + o.UnconvertedAdvertising.Count + o.UnconvertedInvoices.Count
            + o.Domains.Sum(d => d.UnconvertedCosts.Count) > 0;
}
