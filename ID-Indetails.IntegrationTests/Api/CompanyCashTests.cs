using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Company;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

public class CompanyCashTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;

    private async Task<T> OkAsync<T>(Task<HttpResponseMessage> call)
    {
        var response = await call;
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<T>();
    }

    [Fact]
    public async Task A_super_admin_sets_the_first_years_opening_with_a_reason_and_changes_it_later()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        const int first = 2027;

        var year = await OkAsync<CompanyCashYearResponse>(Client.GetAsync($"/api/company/cash/{first}", superAdmin.AccessToken));
        year.FirstYear.ShouldBe(first);
        year.LastClosing.ShouldBeNull();

        var set = await OkAsync<CompanyCashYearResponse>(
            Client.PutJsonAsync($"/api/company/cash/{first}/opening", new { amount = -24_819m, reason = "2026's closing balance" }, superAdmin.AccessToken));
        set.Opening.ShouldBe(-24_819m);
        set.OpeningSet.ShouldBeTrue();
        set.Reason.ShouldBe("2026's closing balance");
        set.SetBy.ShouldNotBeNullOrWhiteSpace();

        var changed = await OkAsync<CompanyCashYearResponse>(
            Client.PutJsonAsync($"/api/company/cash/{first}/opening", new { amount = -23_000m, reason = "The accountant's corrected figure" }, superAdmin.AccessToken));
        changed.Opening.ShouldBe(-23_000m);
        changed.Reason.ShouldBe("The accountant's corrected figure");
    }

    [Fact]
    public async Task The_opening_needs_a_reason_and_a_year_the_cash_book_keeps()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();

        await (await Client.PutJsonAsync("/api/company/cash/2027/opening", new { amount = 100m, reason = "" }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.PutJsonAsync("/api/company/cash/2026/opening", new { amount = 100m, reason = "Too early" }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.GetAsync("/api/company/cash/2026", superAdmin.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);
    }

    [Fact]
    public async Task An_adjustment_is_dated_in_a_year_the_cash_book_keeps_never_ahead_and_always_with_a_reason()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var ahead = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2).ToString("yyyy-MM-dd");

        await (await Client.PostJsonAsync("/api/company/cash/adjustments", new { day = "2026-12-01", amount = 5_000m, reason = "Owner's money" }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.PostJsonAsync("/api/company/cash/adjustments", new { day = ahead, amount = 5_000m, reason = "Owner's money" }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.PostJsonAsync("/api/company/cash/adjustments", new { day = ahead, amount = 0m, reason = "" }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.DeleteAsync("/api/company/cash/adjustments/999999", superAdmin.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);
    }

    [Fact]
    public async Task Only_whoever_sees_the_company_and_its_money_reads_it_and_only_with_financial_write_changes_it()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, admin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);

        await (await Client.GetAsync("/api/company/cash/2027", admin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.PutJsonAsync("/api/company/cash/2027/opening", new { amount = 1m, reason = "x" }, admin.AccessToken))
            .ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.PostJsonAsync("/api/company/cash/adjustments", new { day = "2027-01-05", amount = 1m, reason = "x" }, admin.AccessToken))
            .ShouldFailWithAsync(403, ErrorCodes.Forbidden);
    }
}
