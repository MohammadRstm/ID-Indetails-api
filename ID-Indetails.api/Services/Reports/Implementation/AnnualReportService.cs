using ID_Indetails.api.Business.Reports;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Finance;
using ID_Indetails.api.DTO.Request.Reports;
using ID_Indetails.api.DTO.Response.Company;
using ID_Indetails.api.DTO.Response.Finance;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Company.Abstraction;
using ID_Indetails.api.Services.Documents.Abstraction;
using ID_Indetails.api.Services.Documents.Implementation;
using ID_Indetails.api.Services.MoneySummaries.Abstraction;
using ID_Indetails.api.Services.Reports.Abstraction;

namespace ID_Indetails.api.Services.Reports.Implementation;

/// <summary>
/// Gathers the annual report from what the app already counts: the company overview for the year and the same span of
/// last year, the year's months, each business's money by quarter and its projects, Design's billing and hours. Earned
/// by progress is the monthly report's estimate (<see cref="ProgressEarnings"/>). Each source checks its own permission.
/// </summary>
public sealed class AnnualReportService(
    ICompanyOverviewService overview,
    IDomainFinanceService finance,
    IUtilizationService utilization,
    ProgressEarnings earnings,
    IDocumentService documents,
    IClock clock) : IAnnualReportService
{
    private const int TopProjects = 12;
    private const int TopClients = 8;
    private const int TopPeople = 8;
    private static readonly (string Code, string Name)[] Domains = [(DomainCodes.Design, "Design"), (DomainCodes.Execution, "Execution")];

    public async Task<PdfFile> PdfAsync(int year, CancellationToken cancellationToken = default)
    {
        var today = clock.CompanyToday;
        if (year < MonthlyReportService.MinYear || year > today.Year)
        {
            throw new RequestValidationException(ErrorCodes.ValidationFailed, "year", $"Choose a year from {MonthlyReportService.MinYear} to this year.");
        }

        var report = await GatherAsync(year, today, cancellationToken);
        var letterhead = await documents.LetterheadAsync(cancellationToken);
        return new PdfFile(AnnualReportPdf.Render(report, letterhead), $"annual-report-{year}{(report.InProgress ? "-to-date" : "")}.pdf");
    }

    private async Task<AnnualReport> GatherAsync(int year, DateOnly today, CancellationToken cancellationToken)
    {
        var inProgress = year == today.Year;
        var from = new DateOnly(year, 1, 1);
        var to = inProgress ? today : new DateOnly(year, 12, 31);

        var now = await overview.GetAsync(from, to, cancellationToken);
        var last = await overview.GetAsync(from.AddYears(-1), to.AddYears(-1), cancellationToken);
        var lastYear = last.Revenue == 0 && last.Cost == 0 && last.Expenses == 0 ? null : last;
        var months = await overview.YearAsync(year, cancellationToken);

        var quarters = Enumerable.Range(0, 4)
            .Select(q => (Label: $"Q{q + 1}", From: new DateOnly(year, q * 3 + 1, 1)))
            .Where(q => q.From <= to)
            .Select(q => (q.Label, q.From, To: Min(q.From.AddMonths(3).AddDays(-1), to)))
            .ToList();
        var spans = quarters.Select(q => (q.From, q.To)).Append((From: from, To: to)).ToList();
        var periods = spans.Select(s => new FinancePeriodQuery { From = s.From, To = s.To }).ToList();

        var projects = new List<ReportProject>();
        var clients = new List<(string Client, decimal Received, decimal Profit)>();
        var values = new List<EarningProject>();
        var totals = new Dictionary<string, IReadOnlyList<FinanceDomainPeriodResponse>>();
        FinanceBillingResponse? billing = null;
        var overdue = new List<MoneyAttentionResponse>();
        foreach (var (code, name) in Domains)
        {
            var money = await finance.OverviewAsync(code, new FinanceOverviewQuery { From = from, To = to, Months = 24 }, cancellationToken);
            billing ??= code == DomainCodes.Design ? money.Billing : null;
            overdue.AddRange(money.Attention.Where(a => a.Kind == MoneyAttentionKind.OverdueInvoice));

            var all = (await finance.ProjectsAsync(code, cancellationToken)).Projects;
            var clientOf = all.ToDictionary(p => p.ProjectId, p => p.ClientName);
            values.AddRange(all.Where(p => p.BillingType == BillingType.Client).Select(p => new EarningProject(p.ProjectId, code, p.Revenue)));

            var byPeriod = await finance.ProjectPeriodsAsync(code, periods, cancellationToken);
            totals[code] = byPeriod.Totals;
            foreach (var p in byPeriod.Projects)
            {
                var y = p.Periods[^1];
                if (y.Received == 0 && y.Cost.Total == 0)
                {
                    continue;
                }

                projects.Add(new ReportProject(p.Title, name, y.Received, y.Cost.Total, y.Profit));
                if (clientOf.GetValueOrDefault(p.ProjectId) is { } client)
                {
                    clients.Add((client, y.Received, y.Profit));
                }
            }
        }

        var earned = await earnings.ForAsync(values, spans, cancellationToken);
        var businesses = Domains.Select(d => new AnnualBusiness(
                d.Name,
                quarters.Select((q, i) => Quarter(q.Label, totals[d.Code][i], earned[i].ByDomain.GetValueOrDefault(d.Code))).ToList(),
                Quarter("Year", totals[d.Code][^1], earned[^1].ByDomain.GetValueOrDefault(d.Code))))
            .ToList();
        var shown = projects.OrderByDescending(p => p.Profit).Take(TopProjects)
            .Concat(projects.Where(p => p.Profit < 0).OrderBy(p => p.Profit).Take(TopProjects))
            .DistinctBy(p => (p.Title, p.Business))
            .OrderByDescending(p => p.Profit)
            .ToList();
        var byClient = clients.GroupBy(c => c.Client)
            .Select(g => new AnnualClient(g.Key, g.Sum(c => c.Received), g.Sum(c => c.Profit), g.Count()))
            .OrderByDescending(c => c.Received).Take(TopClients).ToList();
        var hours = await HoursAsync(months.Select(m => m.Month).ToList(), cancellationToken);
        var labour = (await finance.CostsAsync(DomainCodes.Design, new FinancePeriodQuery { From = from, To = to }, cancellationToken)).LabourByPerson.Take(TopPeople).ToList();

        var lastDomains = lastYear?.Domains.ToDictionary(d => d.Domain);
        var top = projects.Count == 0 ? null : projects.MaxBy(p => p.Profit);
        var facts = new AnnualFacts(
            year, inProgress, to,
            months.Select(m => new YearMonth(m.Month, m.Revenue, m.NetProfit)).ToList(),
            now.Revenue, now.GrossProfit, now.NetProfit, lastYear?.Revenue, lastYear?.NetProfit,
            Domains.Select(d => (d.Name, Year: now.Domains.FirstOrDefault(x => x.Domain == d.Code), Last: lastDomains?.GetValueOrDefault(d.Code)))
                .Where(d => d.Year is not null)
                .Select(d => new YearBusiness(d.Name, d.Year!.Revenue, d.Year.Profit, d.Last?.Revenue)).ToList(),
            earned[^1].Earned,
            top is { Profit: > 0 } ? (top.Title, top.Profit) : null,
            projects.Count(p => p.Profit < 0),
            hours.Sum(h => h.Hours.LoggedMinutes), hours.Sum(h => h.Hours.ExpectedMinutes),
            billing!.Position.Overdue, billing.Position.OverdueCount, billing.Position.NotYetInvoiced);

        return new AnnualReport(
            year, inProgress, to, today, now, lastYear, months, businesses, shown, byClient, hours, labour, billing,
            overdue.OrderByDescending(a => a.DaysOverdue ?? 0).ToList(),
            AnnualReportRules.Insights(facts), AnnualReportRules.FollowUps(facts));
    }

    private static QuarterMoney Quarter(string label, FinanceDomainPeriodResponse money, decimal earned)
        => new(label, money.Received, money.Cost.Total, money.Profit, money.Margin, earned);

    /// <summary>Design's hours for each month of the year; a month with nothing to count is left out.</summary>
    private async Task<IReadOnlyList<AnnualHours>> HoursAsync(IReadOnlyList<DateOnly> months, CancellationToken cancellationToken)
    {
        var hours = new List<AnnualHours>();
        foreach (var month in months)
        {
            try
            {
                hours.Add(new AnnualHours(month, (await utilization.MonthAsync(new UtilizationQuery { Month = month }, cancellationToken)).Total));
            }
            catch (NotFoundException)
            {
                // a month before the team logged anything
            }
        }

        return hours;
    }

    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;
}
