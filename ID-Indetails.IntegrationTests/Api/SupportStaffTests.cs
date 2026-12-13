using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Employees;
using ID_Indetails.api.DTO.Response.Messaging;
using ID_Indetails.api.DTO.Response.Payroll;
using ID_Indetails.api.DTO.Response.TimeOff;
using ID_Indetails.api.Enums;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

public class SupportStaffTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);
    private static DateOnly MonthStart => new(Today.Year, Today.Month, 1);

    private async Task<T> OkAsync<T>(Task<HttpResponseMessage> call)
    {
        var response = await call;
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<T>();
    }

    private Task<EmployeeResponse> AddAsync(string token, string firstName = "Yasmine", decimal amount = 200m)
        => OkAsync<EmployeeResponse>(Client.PostJsonAsync("/api/employees/support-staff", new
        {
            firstName, lastName = "Cleaner", position = "Cleaner", startedOn = MonthStart.ToString("yyyy-MM-dd"), amount, currency = "USD",
        }, token));

    [Fact]
    public async Task A_super_admin_adds_support_staff_who_are_active_paid_a_fixed_salary_and_have_no_account()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var staff = await AddAsync(superAdmin.AccessToken);

        staff.Role.ShouldBe(RoleCodes.Staff);
        staff.Status.ShouldBe(UserStatus.Active);
        staff.Domain.ShouldBeNull();
        staff.CurrentPay!.Amount.ShouldBe(200m);

        var salaries = await OkAsync<SalariesResponse>(
            Client.GetAsync($"/api/company/salaries?month={Today:yyyy-MM}&role=staff&pageSize=100", superAdmin.AccessToken));
        var row = salaries.Rows.Items.Single(r => r.UserId == staff.Id);
        row.Amount.ShouldBe(200m);
        row.Total.ShouldBe(200m);
        row.TracksHours.ShouldBeFalse();
    }

    [Fact]
    public async Task Support_staff_never_show_in_chats_and_have_no_sign_in_email_or_role_to_change()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var staff = await AddAsync(superAdmin.AccessToken, "Samir");

        var contacts = await OkAsync<List<ContactResponse>>(Client.GetAsync("/api/messages/contacts", superAdmin.AccessToken));
        contacts.ShouldNotContain(c => c.Id == staff.Id);

        await (await Client.PutJsonAsync($"/api/employees/{staff.Id}/role", new { role = RoleCodes.Employee, domainCode = DomainCodes.Design }, superAdmin.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.SupportStaffHaveNoAccount);
        await (await Client.PostEmptyAsync($"/api/employees/{staff.Id}/sessions/end", superAdmin.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.SupportStaffHaveNoAccount);
        (await Client.PostJsonAsync("/api/auth/forgot-password", new { email = staff.Email })).IsSuccessStatusCode.ShouldBeTrue();
    }

    [Fact]
    public async Task Only_super_admins_add_support_staff()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, admin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);

        await (await Client.PostJsonAsync("/api/employees/support-staff",
                new { firstName = "A", lastName = "B", startedOn = MonthStart.ToString("yyyy-MM-dd"), amount = 200m, currency = "USD" }, admin.AccessToken))
            .ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.PostJsonAsync("/api/employees/support-staff",
                new { firstName = "", lastName = "B", startedOn = MonthStart.ToString("yyyy-MM-dd"), amount = 0m, currency = "USD" }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task A_super_admin_records_their_time_off_this_month_or_later_and_never_twice()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var staff = await AddAsync(superAdmin.AccessToken, "Rima");
        // a Monday a week or more ahead: the one-day request below must hold a working day, or it is refused as such
        // before the overlap is checked (a run on a Sunday picked the next Sunday)
        var first = Today.AddDays(7);
        while (first.DayOfWeek != DayOfWeek.Monday) first = first.AddDays(1);
        var last = first.AddDays(6);

        var recorded = await OkAsync<TimeOffResponse>(Client.PostJsonAsync("/api/time-off/support-staff",
            new { userId = staff.Id, firstDay = first.ToString("yyyy-MM-dd"), lastDay = last.ToString("yyyy-MM-dd"), isPaid = false, note = "Family" },
            superAdmin.AccessToken));
        recorded.Status.ShouldBe(TimeOffStatus.Approved);
        recorded.IsPaid.ShouldBe(false);

        await (await Client.PostJsonAsync("/api/time-off/support-staff",
                new { userId = staff.Id, firstDay = first.ToString("yyyy-MM-dd"), lastDay = first.ToString("yyyy-MM-dd"), isPaid = true },
                superAdmin.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.TimeOffOverlaps);
        await (await Client.PostJsonAsync("/api/time-off/support-staff",
                new { userId = staff.Id, firstDay = MonthStart.AddDays(-3).ToString("yyyy-MM-dd"), lastDay = MonthStart.AddDays(-2).ToString("yyyy-MM-dd"), isPaid = true },
                superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);

        var (_, _, designer) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        await (await Client.PostJsonAsync("/api/time-off/support-staff",
                new { userId = designer.User.Id, firstDay = first.ToString("yyyy-MM-dd"), lastDay = first.ToString("yyyy-MM-dd"), isPaid = true },
                superAdmin.AccessToken))
            .ShouldFailWithAsync(404, ErrorCodes.NotFound);
    }

    [Fact]
    public async Task Taken_back_after_leaving_they_are_active_again_without_an_invitation()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var staff = await AddAsync(superAdmin.AccessToken, "Fadi");

        (await Client.PostEmptyAsync($"/api/employees/{staff.Id}/deactivate", superAdmin.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
        var back = await OkAsync<EmployeeResponse>(Client.PostEmptyAsync($"/api/employees/{staff.Id}/reactivate", superAdmin.AccessToken));
        back.Status.ShouldBe(UserStatus.Active);
    }
}
