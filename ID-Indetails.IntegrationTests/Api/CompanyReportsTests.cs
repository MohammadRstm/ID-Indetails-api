using ID_Indetails.api.Constants;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

public class CompanyReportsTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;
    private ProjectTestSteps Projects => new(_steps);

    private static string MonthOf(DateTime utc) => new DateOnly(utc.Year, utc.Month, 1).ToString("yyyy-MM-dd");

    [Fact]
    public async Task A_super_admin_downloads_the_monthly_report_as_a_pdf()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, designer) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        await new WorkEntryTestSteps(_steps).InsertAsync(designer.User.Id, project.Id,
            DateTime.UtcNow.AddHours(-3).ToString("yyyy-MM-dd HH:mm:ss"), DateTime.UtcNow.AddHours(-2).ToString("yyyy-MM-dd HH:mm:ss"));

        foreach (var month in new[] { MonthOf(DateTime.UtcNow), MonthOf(DateTime.UtcNow.AddMonths(-1)) })
        {
            var pdf = await Client.GetAsync($"/api/company/reports/monthly?month={month}", superAdmin.AccessToken);
            ((int)pdf.StatusCode).ShouldBe(200, await pdf.Content.ReadAsStringAsync());
            pdf.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
            pdf.Content.Headers.ContentDisposition!.FileName!.ShouldContain($"monthly-report-{month[..7]}");
            (await pdf.Content.ReadAsByteArrayAsync()).Take(4).ShouldBe("%PDF"u8.ToArray());
        }
    }

    [Fact]
    public async Task Only_a_month_up_to_this_one_and_only_for_whoever_sees_the_company_and_its_money()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, admin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);

        await (await Client.GetAsync($"/api/company/reports/monthly?month={MonthOf(DateTime.UtcNow.AddMonths(2))}", superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.GetAsync("/api/company/reports/monthly?month=2026-11-15", superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.GetAsync($"/api/company/reports/monthly?month={MonthOf(DateTime.UtcNow)}", admin.AccessToken))
            .ShouldFailWithAsync(403, ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task A_super_admin_downloads_the_annual_report_of_this_year_so_far_or_of_a_past_year()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, admin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var year = DateTime.UtcNow.Year;

        foreach (var (asked, name) in new[] { (year, $"annual-report-{year}-to-date"), (year - 1, $"annual-report-{year - 1}") })
        {
            var pdf = await Client.GetAsync($"/api/company/reports/annual?year={asked}", superAdmin.AccessToken);
            ((int)pdf.StatusCode).ShouldBe(200, await pdf.Content.ReadAsStringAsync());
            pdf.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
            pdf.Content.Headers.ContentDisposition!.FileName!.ShouldContain(name);
            (await pdf.Content.ReadAsByteArrayAsync()).Take(4).ShouldBe("%PDF"u8.ToArray());
        }

        await (await Client.GetAsync($"/api/company/reports/annual?year={year + 1}", superAdmin.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.GetAsync($"/api/company/reports/annual?year={year}", admin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
    }
}

