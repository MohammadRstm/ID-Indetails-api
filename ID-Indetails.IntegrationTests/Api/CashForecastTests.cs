using System.Net;
using System.Text.Json.Nodes;
using ID_Indetails.api.Business.Finance.Intelligence;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Insights;
using ID_Indetails.api.DTO.Response.Proton;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// The company's cash forecast: only for those who see both the money and the company, with the salary total only for
/// those who see Salaries; and Proton reading it with the country's outlook to look up. The classes share one
/// database, so no total is asserted: only who sees what, and the forecast's shape.
/// </summary>
public class CashForecastTests(ProtonApiFactory api) : IClassFixture<ProtonApiFactory>
{
    private const string Url = "/api/finance/insights/company/forecast";

    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;

    [Fact]
    public async Task A_super_admin_sees_the_months_ahead_in_three_cases_with_the_salary_total()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();

        var forecast = await (await Client.GetAsync($"{Url}?months=4", superAdmin.AccessToken)).ReadAsync<CashForecastResponse>();

        forecast.Months.ShouldBe(4);
        forecast.Ahead.Count.ShouldBe(4);
        forecast.Ahead[0].Month.ShouldBe(new DateOnly(forecast.Today.Year, forecast.Today.Month, 1).AddMonths(1));
        forecast.SalariesIncluded.ShouldBeTrue();
        forecast.Pace.Payroll.ShouldNotBeNull();
        forecast.Ahead.ShouldAllBe(m => m.Payroll != null);
        forecast.Country.ShouldBe("Lebanon");
        forecast.Cases.Select(c => c.Case).ShouldBe([CashForecastRules.Case.Expected, CashForecastRules.Case.Cautious, CashForecastRules.Case.Worse]);
        // costs go on whatever comes in, so the worse case never ends above the expected one
        forecast.Ahead.ShouldAllBe(m => m.Worse.Cumulative <= m.Expected.Cumulative && m.Worse.Out == m.Expected.Out);
        forecast.Owed.AtRiskWorse.ShouldBe(forecast.Owed.Overdue);

        (await (await Client.GetAsync(Url, superAdmin.AccessToken)).ReadAsync<CashForecastResponse>()).Ahead.Count.ShouldBe(3);
        (await Client.GetAsync($"{Url}?months=7", superAdmin.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Without_the_money_and_the_company_there_is_no_forecast_and_without_salaries_it_holds_no_pay()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, admin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);

        (await Client.GetAsync(Url, admin.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var granted = await Client.PutJsonAsync($"/api/users/{admin.User.Id}/permissions",
            new
            {
                changes = new[]
                {
                    new { code = PermissionCodes.CompanyView, action = "grant", reason = "Test" },
                    new { code = PermissionCodes.FinancialView, action = "grant", reason = "Test" },
                },
            }, superAdmin.AccessToken);
        granted.IsSuccessStatusCode.ShouldBeTrue(await granted.Content.ReadAsStringAsync());
        var reply = await Client.GetAsync(Url, admin.AccessToken);
        reply.StatusCode.ShouldBe(HttpStatusCode.OK, await reply.Content.ReadAsStringAsync());
        var forecast = await reply.ReadAsync<CashForecastResponse>();

        forecast.SalariesIncluded.ShouldBeFalse();
        forecast.Pace.Payroll.ShouldBeNull();
        forecast.Ahead.ShouldAllBe(m => m.Payroll == null);
        forecast.Basis.LeftOut.ShouldContain(l => l.StartsWith("Salaries"));
        // a business they can't see: what its clients owe is left out
        forecast.Basis.LeftOut.ShouldContain(l => l.Contains("Execution"));
    }

    [Fact]
    public async Task Proton_reads_the_forecast_knowing_the_country_and_that_its_outlook_cant_be_looked_up_with_the_web_off()
    {
        api.Anthropic.Reset();
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        api.Anthropic.Reply(FakeAnthropic.ToolUse("forecast_company_cash", new { months = 2 }), FakeAnthropic.Text("Here are the next two months."));

        var response = await Client.PostJsonAsync("/api/proton/messages", new { text = "How will cash look over the next two months?" }, superAdmin.AccessToken);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        var reply = await response.ReadAsync<ProtonReplyResponse>();

        api.Anthropic.Requests[0].ToJsonString().ShouldContain("The company works in: Lebanon. Web search: switched off.");
        var result = JsonNode.Parse(api.Anthropic.ToolResults(1).Single()["content"]!.GetValue<string>())!["data"]!;
        result["outlook"]!.GetValue<string>().ShouldContain("can't be checked");
        result["forecast"]!["ahead"]!.AsArray().Count.ShouldBe(2);
        result["note"]!.GetValue<string>().ShouldContain("never split it");
        reply.Sources.ShouldContain(s => s.Label == "The company's cash forecast");
    }
}
