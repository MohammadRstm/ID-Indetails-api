using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.Finance;
using ID_Indetails.api.DTO.Response.Projects;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

public class ProjectListTotalsTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;

    private async Task<T> OkAsync<T>(string url, string token)
    {
        var response = await Client.GetAsync(url, token);
        ((int)response.StatusCode).ShouldBe(200, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<T>();
    }

    [Fact]
    public async Task Totals_add_up_the_money_of_every_project_the_filters_match_whatever_the_page()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, admin) = await _steps.MoneyAdminAsync(superAdmin, DomainCodes.Design);
        var (_, _, designer) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var client = await new ProjectTestSteps(_steps).CreateProjectAsync(admin.AccessToken, DomainCodes.Design, revenue: 10_000m);
        var created = await Client.PostJsonAsync("/api/projects", new { title = "Studio tooling", billingType = "internal" }, admin.AccessToken);
        ((int)created.StatusCode).ShouldBe(201, await created.Content.ReadAsStringAsync());
        var tooling = await created.ReadAsync<ProjectResponse>();
        foreach (var (projectId, amount) in new[] { (client.Id, 500m), (tooling.Id, 200m) })
        {
            (await Client.PostJsonAsync($"/api/projects/{projectId}/expenses",
                new { label = "Prints", amount, currency = "USD", spentOn = "2026-06-15" }, admin.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
        }

        // One project a page: the totals still cover both.
        var totals = await OkAsync<ProjectListTotalsResponse>("/api/projects/totals?domain=design&pageSize=1", admin.AccessToken);
        var rows = (await OkAsync<PagedResponse<ProjectSummaryResponse>>("/api/projects?domain=design&pageSize=100", admin.AccessToken)).Items;
        totals.Projects.ShouldBe(2);
        totals.ClientProjects.ShouldBe(1);
        totals.InternalProjects.ShouldBe(1);
        totals.Revenue.ShouldBe(10_000m);
        totals.Cost.ShouldBe(700m);
        totals.Profit.ShouldBe(rows.Single(r => r.Id == client.Id).Money!.Profit);
        totals.InternalCost.ShouldBe(200m);
        totals.HasUnconverted.ShouldBeFalse();
        // one price so far: an average, nothing to deviate from it
        (totals.Prices.Average, totals.Prices.Deviation).ShouldBe((10_000m, null));

        var inHouse = await OkAsync<ProjectListTotalsResponse>("/api/projects/totals?billingType=internal", admin.AccessToken);
        inHouse.Projects.ShouldBe(1);
        inHouse.Revenue.ShouldBe(0m);
        (inHouse.Prices.Average, inHouse.Prices.Projects.Count).ShouldBe((null, 0));

        // a project without a price is left out, not counted as 0
        var second = await new ProjectTestSteps(_steps).CreateProjectAsync(admin.AccessToken, DomainCodes.Design, revenue: 20_000m);
        await new ProjectTestSteps(_steps).CreateProjectAsync(admin.AccessToken, DomainCodes.Design, revenue: 0m);
        var prices = (await OkAsync<ProjectListTotalsResponse>("/api/projects/totals?domain=design", admin.AccessToken)).Prices;
        (prices.Average, prices.Deviation, prices.UsualFrom, prices.UsualTo).ShouldBe((15_000m, 5_000m, 10_000m, 20_000m));
        prices.Projects.Select(p => p.ProjectId).ShouldBe([client.Id, second.Id], ignoreOrder: true);

        // paying one project ahead leaves what is owed on the other as it was
        (await Client.PostJsonAsync($"/api/projects/{second.Id}/payments", new { amount = 21_000m, currency = "USD", method = "bank" }, admin.AccessToken))
            .IsSuccessStatusCode.ShouldBeTrue();
        (await OkAsync<FinanceSummaryResponse>("/api/finance/design/summary?from=2026-01-01", admin.AccessToken)).Billing.Owed.ShouldBe(10_000m);
        (await OkAsync<PagedResponse<ProjectSummaryResponse>>("/api/projects?domain=design&owing=true", admin.AccessToken))
            .Items.ShouldHaveSingleItem().Id.ShouldBe(client.Id);
        (await OkAsync<ProjectListTotalsResponse>("/api/projects/totals?domain=design&owing=true", admin.AccessToken)).Projects.ShouldBe(1);
        await (await Client.GetAsync("/api/projects?owing=true", designer.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);

        await (await Client.GetAsync("/api/projects/totals", designer.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);

        // The Financials export has the same projects, then the period's totals.
        var export = await Client.GetAsync("/api/finance/design/projects/export?from=2026-01-01&to=2026-06-30", admin.AccessToken);
        ((int)export.StatusCode).ShouldBe(200, await export.Content.ReadAsStringAsync());
        export.Content.Headers.ContentType!.MediaType.ShouldBe("text/csv");
        var csv = await export.Content.ReadAsStringAsync();
        csv.ShouldContain("Project,Code,Client,Status,Billing,Revenue,Currency,Hours,Labour cost,Expenses,Site expenses,Ground labour,Total cost,Profit,Margin %");
        csv.ShouldContain($"Studio tooling,{tooling.Code},Internal,active,Internal,0.00,USD,0.00,0.00,200.00,0.00,0.00,200.00,");
        csv.ShouldContain("Period,2026-01-01 to 2026-06-30");
        // the period's revenue is the money received in it, and says so
        csv.ShouldContain("Revenue received,");
        csv.ShouldNotContain("Revenue recognised");
        await (await Client.GetAsync("/api/finance/design/projects/export", designer.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
    }
}
