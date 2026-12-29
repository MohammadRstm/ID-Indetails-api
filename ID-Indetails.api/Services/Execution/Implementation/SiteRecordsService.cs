using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Auth;
using ID_Indetails.api.Business.Employees;
using ID_Indetails.api.Business.Execution;
using ID_Indetails.api.Business.Finance;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Execution;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.Execution;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Repositories.Employees.Abstraction;
using ID_Indetails.api.Repositories.Execution.Abstraction;
using ID_Indetails.api.Repositories.Finance.Abstraction;
using ID_Indetails.api.Services.Auth.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Execution.Abstraction;
using ID_Indetails.api.Services.Finance.Abstraction;

namespace ID_Indetails.api.Services.Execution.Implementation;

public sealed class SiteRecordsService(
    ICurrentUser currentUser,
    IPermissionService permissions,
    IEmployeeRepository employees,
    ISiteRecordsRepository records,
    IProjectFinanceRepository financeSources,
    IProjectFinanceService finance,
    IClock clock) : ISiteRecordsService
{

    public async Task<IReadOnlyList<SiteSummaryResponse>> SummariesAsync(SiteSummaryQuery query, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(cancellationToken);
        var sites = await records.SitesAsync(query.Ids.Distinct().ToList(), actor.VisibleDomains, cancellationToken);
        if (sites.Count == 0)
        {
            return [];
        }

        var money = await finance.GetAsync(sites, cancellationToken);
        var activity = (await records.ActivityAsync(sites.Select(s => s.Id).ToList(), actor.UserId, cancellationToken))
            .ToDictionary(a => a.ProjectId);
        // a site's cost totals are company money: counts for everyone who sees the site, amounts only with financial:view
        var seesMoney = actor.Has(PermissionCodes.FinancialView);

        return query.Ids.Distinct()
            .Where(money.ContainsKey)
            .Select(id => new SiteSummaryResponse(
                id,
                activity[id].MaterialCount,
                seesMoney ? money[id].Costs.SiteExpenses : null,
                activity[id].ReportedWeeks,
                seesMoney ? money[id].Costs.GroundLabour : null,
                activity[id].LastRecordedAt))
            .ToList();
    }

    public async Task<SiteRecordsResponse> MineAsync(SiteRecordsQuery query, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(cancellationToken);
        return await DescribeAsync(actor, actor.UserId, query, cancellationToken);
    }

    public async Task<SiteRecordsResponse> OfAsync(long userId, SiteRecordsQuery query, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(cancellationToken);
        return await DescribeAsync(actor, userId, query, cancellationToken);
    }

    private Task<UserAccess> ActorAsync(CancellationToken cancellationToken)
        => permissions.GetAccessAsync(currentUser.Id, cancellationToken);

    private async Task<SiteRecordsResponse> DescribeAsync(UserAccess actor, long userId, SiteRecordsQuery query, CancellationToken cancellationToken)
    {
        var person = await employees.GetAsync(userId, cancellationToken);
        if (person is null || (userId != actor.UserId && !EmployeeRules.CanSee(actor, person.Domain, person.IsHybrid)))
        {
            throw new NotFoundException("Employee not found.");
        }

        var materials = await records.MaterialsByAsync(userId, actor.VisibleDomains, cancellationToken);
        var weeks = await records.LabourWeeksByAsync(userId, actor.VisibleDomains, cancellationToken);
        // in dollars at the rate of the day it was spent, as in the site's money; one with no rate can't be added in
        var rates = new ExchangeRateTable(await financeSources.ExchangeRatesAsync(cancellationToken));
        var all = materials
            .Select(m => (Row: m, Usd: rates.ToUsd(m.Cost, m.Currency, m.SpentOn)))
            .Where(m => m.Usd is not null)
            .Select(m => new SiteRecords.Record(
                SiteRecords.Kind.Material, m.Row.Id, m.Row.ProjectId, clock.ToCompanyDate(m.Row.AddedAt), m.Row.AddedAt, m.Row.Name, m.Usd!.Value))
            .Concat(weeks.Select(w => new SiteRecords.Record(
                SiteRecords.Kind.LabourWeek, w.Id, w.ProjectId, clock.ToCompanyDate(w.SubmittedAt), w.SubmittedAt, w.WeekStart.ToString("yyyy-MM-dd"), w.Total)))
            .ToList();

        var summary = SiteRecords.Summarise(all, clock.CompanyToday);
        var sites = (await records.SitesAsync(summary.Projects.Select(p => p.ProjectId).ToList(), actor.VisibleDomains, cancellationToken))
            .ToDictionary(p => p.Id);

        return new SiteRecordsResponse
        {
            Person = new PersonRefResponse(person.Id, $"{person.FirstName} {person.LastName}".Trim() is { Length: > 0 } name ? name : person.Email),
            MaterialCount = summary.MaterialCount,
            Materials = summary.Materials,
            LabourWeeks = summary.LabourWeeks,
            Labour = summary.Labour,
            Total = summary.Total,
            ThisQuarter = summary.ThisQuarter,
            ActiveDays = summary.ActiveDays,
            Weeks = summary.Weeks.Select(w => new SiteRecordsWeekResponse(w.WeekStart, w.Materials, w.Labour, w.Value)).ToList(),
            Projects = summary.Projects
                .Select(p => new SiteRecordsProjectResponse(
                    p.ProjectId, sites[p.ProjectId].Title, sites[p.ProjectId].Status, p.MaterialCount, p.Materials, p.LabourWeeks, p.Labour, p.LastRecordedAt))
                .ToList(),
            Recent = all
                .OrderByDescending(r => r.At)
                .Skip((query.RecentPage - 1) * query.RecentPageSize)
                .Take(query.RecentPageSize)
                .Select(r => new SiteRecordResponse(r.Kind, r.Id, r.ProjectId, sites[r.ProjectId].Title, r.At, r.Label, r.Amount))
                .ToList(),
            RecentTotal = all.Count,
        };
    }
}
