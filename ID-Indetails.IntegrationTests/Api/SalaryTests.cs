using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Company;
using ID_Indetails.api.DTO.Response.Employees;
using ID_Indetails.api.DTO.Response.Payroll;
using MySqlConnector;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// June 2026: 22 Monday–Friday working days under the seeded 9–5 week (7h required, a paid 1h break).
/// Beirut is UTC+3 in June, so 06:00 UTC is 09:00 there.
/// </summary>
public class SalaryTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;

    private async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await api.Database.OpenConnectionAsync();
        await using var command = new MySqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync();
    }

    private async Task<T> OkAsync<T>(Task<HttpResponseMessage> call)
    {
        var response = await call;
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<T>();
    }

    /// <summary>
    /// Someone who joined on 1 January 2026 with 1,760 a month: 10 an hour in June (176 paid hours), and overtime from
    /// 9.57 an hour (1,760 ÷ 184, the rate suggested when no other is given).
    /// </summary>
    private async Task<AuthResponse> SalariedAsync(AuthResponse superAdmin, string domain)
    {
        var (_, _, person) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, domain);
        await _steps.SetJoinedOnAsync(person.User.Id, "2026-01-01");
        (await Client.PostJsonAsync($"/api/employees/{person.User.Id}/pay",
            new { amount = 1760m, currency = "USD", effectiveFrom = "2026-01-01" }, superAdmin.AccessToken))
            .IsSuccessStatusCode.ShouldBeTrue();
        return person;
    }

    [Fact]
    public async Task A_closed_month_deducts_the_shortfall_and_excused_days_restore_the_full_salary()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var designer = await SalariedAsync(superAdmin, DomainCodes.Design);
        var project = await new ProjectTestSteps(_steps).CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);

        // One 8-hour day on Monday 1 June: 7h within hours and 1h beyond the day's requirement.
        await ExecuteAsync(
            "INSERT INTO work_entries (user_id, project_id, description, started_at, ended_at, created_at) " +
            "VALUES (@u, @p, 'Drawings', '2026-06-01 06:00:00', '2026-06-01 14:00:00', UTC_TIMESTAMP(3))",
            ("@u", designer.User.Id), ("@p", project.Id));

        var url = $"/api/company/salaries/{designer.User.Id}?month=2026-06";
        var short_ = await OkAsync<SalaryDetailResponse>(Client.GetAsync(url, superAdmin.AccessToken));

        // 21 missed days, 8,760 minutes short after the made-up hour: 20 whole days still owed (each costs the
        // full paid day, 8h) and 6h of the last one.
        short_.Salary.ExpectedMinutes.ShouldBe(22 * 420);
        short_.Salary.MadeUpMinutes.ShouldBe(60);
        short_.Salary.ShortMinutes.ShouldBe(8760);
        short_.Salary.Flagged.ShouldBeTrue();
        short_.MissedDays.Count.ShouldBe(21);
        short_.DeductionMinutes.ShouldBe(8760 + 20 * 60);
        short_.Salary.HourlyRate.ShouldBe(10m);
        short_.Salary.BasePay.ShouldBe(100m); // 1,760 less 166h at 10
        short_.OvertimeWork.ShouldHaveSingleItem().MadeUpMinutes.ShouldBe(60);
        short_.WorkingDays.Count.ShouldBe(22);
        short_.WorkingDays.ShouldAllBe(d => d.RequiredMinutes == 420 && d.Date.DayOfWeek != DayOfWeek.Saturday && d.Date.DayOfWeek != DayOfWeek.Sunday);

        // where the hours went: the day's 7h in schedule and the made-up hour, both at 10 an hour
        var onProject = short_.Projects.ShouldHaveSingleItem();
        onProject.ProjectId.ShouldBe(project.Id);
        onProject.Title.ShouldBe(project.Title);
        onProject.Entries.ShouldBe(1);
        onProject.NormalMinutes.ShouldBe(420);
        onProject.MadeUpMinutes.ShouldBe(60);
        onProject.OvertimeMinutes.ShouldBe(0);
        onProject.Pay.ShouldBe(80m);
        onProject.Currency.ShouldBe("USD");

        var list = await OkAsync<SalariesResponse>(Client.GetAsync($"/api/company/salaries?month=2026-06&search={designer.User.Email}", superAdmin.AccessToken));
        list.Summary.ExpectedMinutes.ShouldBe(22 * 420);

        // Excusing the other days clears the shortfall; the extra hour is then paid as overtime at the overtime rate,
        // 1x (the seeded multiplier).
        var otherDays = Enumerable.Range(2, 29).Select(d => $"2026-06-{d:00}").ToArray();
        var excuse = await OkAsync<HourExcuseResponse>(Client.PostJsonAsync($"/api/employees/{designer.User.Id}/hour-excuses",
            new { month = "2026-06", kind = "days", days = otherDays }, superAdmin.AccessToken));
        excuse.Note.ShouldBe("Day off");
        // the feed says how much was excused
        (await _steps.ScalarAsync<int>(
            "SELECT JSON_EXTRACT(payload, '$.days') FROM activity_events WHERE kind = 'hours_excused' AND subject_id = @u", ("@u", designer.User.Id)))
            .ShouldBe(29);

        var excused = await OkAsync<SalaryDetailResponse>(Client.GetAsync(url, superAdmin.AccessToken));
        excused.Salary.ShortMinutes.ShouldBe(0);
        excused.Salary.BasePay.ShouldBe(1760m);
        excused.Salary.OvertimeRate.ShouldBe(9.57m);
        excused.Salary.OvertimePay.ShouldBe(9.57m);
        excused.Excuses.ShouldHaveSingleItem();
        excused.Projects.ShouldHaveSingleItem().OvertimeMinutes.ShouldBe(60);
        excused.Projects[0].MadeUpMinutes.ShouldBe(0);

        (await Client.DeleteAsync($"/api/hour-excuses/{excuse.Id}", superAdmin.AccessToken)).StatusCode
            .ShouldBe(System.Net.HttpStatusCode.NoContent);
        (await OkAsync<SalaryDetailResponse>(Client.GetAsync(url, superAdmin.AccessToken))).Salary.Flagged.ShouldBeTrue();
    }

    [Fact]
    public async Task Execution_staff_are_paid_their_salary_without_an_hours_ledger()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var siteWorker = await SalariedAsync(superAdmin, DomainCodes.Execution);

        var list = await OkAsync<SalariesResponse>(Client.GetAsync($"/api/company/salaries?month=2026-06&search={siteWorker.User.Email}", superAdmin.AccessToken));

        var row = list.Rows.Items.ShouldHaveSingleItem();
        row.TracksHours.ShouldBeFalse();
        row.ExpectedMinutes.ShouldBeNull();
        list.Summary.ExpectedMinutes.ShouldBeNull();
        row.Total.ShouldBe(1760m);
        list.InProgress.ShouldBeFalse();
        (await OkAsync<SalaryDetailResponse>(Client.GetAsync($"/api/company/salaries/{siteWorker.User.Id}?month=2026-06", superAdmin.AccessToken)))
            .Projects.ShouldBeEmpty();
        list.Totals.ShouldHaveSingleItem().Currency.ShouldBe("USD");

        // a closed month: the salary, earned in full
        row.MonthlyPay.ShouldBe(1760m);
        row.EarnedSoFar.ShouldBe(1760m);
        row.FullMonthEstimate.ShouldBeNull();
        list.Totals[0].EarnedSoFar.ShouldBe(1760m);

        // this month, still running: earned so far, and the full month as things stand
        var now = (await OkAsync<SalariesResponse>(Client.GetAsync($"/api/company/salaries?search={siteWorker.User.Email}", superAdmin.AccessToken)))
            .Rows.Items.ShouldHaveSingleItem();
        now.FullMonthEstimate.ShouldBe(1760m);
        now.EarnedSoFar.ShouldBeLessThanOrEqualTo(1760m);
    }

    [Fact]
    public async Task Moving_into_Design_leaves_the_months_on_site_as_they_were_paid()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var worker = await SalariedAsync(superAdmin, DomainCodes.Execution);
        var department = await _steps.CreateTeamAsync(superAdmin, DomainCodes.Design, "Studio");

        async Task<SalaryRowResponse> SalaryAsync(string month)
            => (await OkAsync<SalaryDetailResponse>(Client.GetAsync($"/api/company/salaries/{worker.User.Id}?month={month}", superAdmin.AccessToken))).Salary;
        async Task<decimal> JuneFixedSalariesAsync()
            => (await OkAsync<CompanyOverviewResponse>(Client.GetAsync("/api/company/overview?from=2026-06-01&to=2026-06-30", superAdmin.AccessToken))).FixedSalaries;
        Task<MyHoursResponse> HoursAsync()
            => OkAsync<MyHoursResponse>(Client.GetAsync($"/api/employees/{worker.User.Id}/hours?page=1", superAdmin.AccessToken));
        var fixedSalaries = await JuneFixedSalariesAsync();

        // Moved today: June was worked on site, so it is still paid whole, with no hours missing from it. The month of the
        // move asks for none either, so their hours balance has no month yet.
        await OkAsync<EmployeeResponse>(Client.PutJsonAsync($"/api/employees/{worker.User.Id}/domain",
            new { domainCode = DomainCodes.Design, teamId = department.Id }, superAdmin.AccessToken));
        var june = await SalaryAsync("2026-06");
        june.TracksHours.ShouldBeFalse();
        june.Total.ShouldBe(1760m);
        (await JuneFixedSalariesAsync()).ShouldBe(fixedSalaries);
        (await HoursAsync()).TotalMonths.ShouldBe(0);

        // Moved on Monday 15 June instead (the move the API recorded, set back): June stays a fixed salary to its end, and
        // from July their hours are asked for.
        await ExecuteAsync(
            "UPDATE activity_events SET occurred_at = '2026-06-15 08:00:00' WHERE kind = @kind AND subject_type = 'user' AND subject_id = @u",
            ("@kind", ActivityEventKinds.EmployeeMoved), ("@u", worker.User.Id));
        (await SalaryAsync("2026-06")).Total.ShouldBe(1760m);
        var july = await SalaryAsync("2026-07");
        july.TracksHours.ShouldBeTrue();
        july.Flagged.ShouldBeTrue();
        var hours = await HoursAsync();
        hours.TotalMonths.ShouldBeGreaterThan(0);
        hours.Months.ShouldAllBe(m => m.Month >= new DateOnly(2026, 7, 1));
    }

    [Fact]
    public async Task A_super_admin_is_paid_their_salary_whatever_hours_they_log()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, partner) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.SuperAdmin, null,
            new { amount = 1760m, currency = "USD", effectiveFrom = "2026-01-01" });
        await _steps.SetJoinedOnAsync(partner.User.Id, "2026-01-01");

        // a fixed salary can't be left out of an invitation
        await (await Client.PostJsonAsync("/api/invitations", new
            {
                email = $"admin-{Guid.NewGuid():N}@example.test",
                role = RoleCodes.Admin,
                domainCode = DomainCodes.Design,
            }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);

        // Saturday 6 June, a day off: overtime for anyone else (written straight to the database: super admins can't log hours)
        var project = await new ProjectTestSteps(_steps).CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        await ExecuteAsync(
            "INSERT INTO work_entries (user_id, project_id, description, started_at, ended_at, created_at) " +
            "VALUES (@u, @p, 'Review', '2026-06-06 06:00:00', '2026-06-06 10:00:00', UTC_TIMESTAMP(3))",
            ("@u", partner.User.Id), ("@p", project.Id));

        var list = await OkAsync<SalariesResponse>(Client.GetAsync($"/api/company/salaries?month=2026-06&search={partner.User.Email}", superAdmin.AccessToken));
        var row = list.Rows.Items.ShouldHaveSingleItem();
        row.Domain.ShouldBeNull();
        row.TracksHours.ShouldBeFalse();
        row.ExpectedMinutes.ShouldBeNull();
        row.OvertimeMinutes.ShouldBe(0);
        row.OvertimePay.ShouldBe(0m);
        row.Total.ShouldBe(1760m);
        var detail = await OkAsync<SalaryDetailResponse>(Client.GetAsync($"/api/company/salaries/{partner.User.Id}?month=2026-06", superAdmin.AccessToken));
        detail.Projects.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unpaid_day_off_is_deducted_as_a_full_paid_day()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var siteWorker = await SalariedAsync(superAdmin, DomainCodes.Execution);

        await OkAsync<HourExcuseResponse>(Client.PostJsonAsync($"/api/employees/{siteWorker.User.Id}/hour-excuses",
            new { month = "2026-06", kind = "days", days = new[] { "2026-06-03" }, isPaid = false }, superAdmin.AccessToken));

        var detail = await OkAsync<SalaryDetailResponse>(Client.GetAsync($"/api/company/salaries/{siteWorker.User.Id}?month=2026-06", superAdmin.AccessToken));
        detail.DeductionMinutes.ShouldBe(480);
        detail.Salary.Deduction.ShouldBe(80m);
        detail.Salary.Total.ShouldBe(1680m);
    }

    [Fact]
    public async Task The_year_shows_what_each_person_is_owed_month_by_month()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var siteWorker = await SalariedAsync(superAdmin, DomainCodes.Execution);

        var year = await OkAsync<SalaryYearResponse>(Client.GetAsync($"/api/company/salaries/year?year=2026&search={siteWorker.User.Email}", superAdmin.AccessToken));

        year.Months[0].ShouldBe(new DateOnly(2026, 1, 1));
        var row = year.Rows.ShouldHaveSingleItem();
        row.UserId.ShouldBe(siteWorker.User.Id);
        var june = row.Months.Single(m => m.Month == new DateOnly(2026, 6, 1));
        june.Amount.ShouldBe(1760m);
        june.Total.ShouldBe(1760m);
        year.Totals.Single(t => t.Month == new DateOnly(2026, 6, 1)).Total.ShouldBe(1760m);

        await (await Client.GetAsync("/api/company/salaries/year?year=2099", superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.SalaryMonthInFuture);
    }

    [Fact]
    public async Task People_with_no_pay_set_are_listed_apart()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, unpaid) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);

        var list = await OkAsync<SalariesResponse>(Client.GetAsync($"/api/company/salaries?search={unpaid.User.Email}", superAdmin.AccessToken));

        list.Rows.Items.ShouldBeEmpty();
        list.WithoutPay.ShouldHaveSingleItem().UserId.ShouldBe(unpaid.User.Id);
    }

    [Fact]
    public async Task The_export_is_a_csv_of_the_filtered_list_with_totals()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var siteWorker = await SalariedAsync(superAdmin, DomainCodes.Execution);

        var response = await Client.GetAsync($"/api/company/salaries/export?month=2026-06&search={siteWorker.User.Email}", superAdmin.AccessToken);
        response.IsSuccessStatusCode.ShouldBeTrue();
        response.Content.Headers.ContentType!.MediaType.ShouldBe("text/csv");

        var csv = await response.Content.ReadAsStringAsync();
        csv.ShouldContain("Month,Employee,Email");
        csv.ShouldContain(siteWorker.User.Email);
        csv.ShouldContain("TOTAL");
        csv.ShouldContain("1760.00");
    }

    [Fact]
    public async Task The_pdf_is_the_filtered_list_as_a_file_for_salary_view_holders_only()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, admin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var siteWorker = await SalariedAsync(superAdmin, DomainCodes.Execution);

        var response = await Client.GetAsync($"/api/company/salaries/pdf?month=2026-06&search={siteWorker.User.Email}", superAdmin.AccessToken);
        ((int)response.StatusCode).ShouldBe(200, await response.Content.ReadAsStringAsync());
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        response.Content.Headers.ContentDisposition!.FileName!.Trim('"').ShouldBe("salaries-2026-06.pdf");
        System.Text.Encoding.ASCII.GetString(await response.Content.ReadAsByteArrayAsync(), 0, 5).ShouldBe("%PDF-");

        var inDomain = await Client.GetAsync($"/api/company/salaries/pdf?month=2026-06&domain=execution&role=employee&search={siteWorker.User.Email}", superAdmin.AccessToken);
        ((int)inDomain.StatusCode).ShouldBe(200);
        inDomain.Content.Headers.ContentDisposition!.FileName!.Trim('"').ShouldBe("salaries-2026-06-execution.pdf");

        await (await Client.GetAsync("/api/company/salaries/pdf?month=2026-06", admin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.GetAsync("/api/company/salaries/pdf?month=2099-01", superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.SalaryMonthInFuture);
    }

    [Fact]
    public async Task Salaries_can_be_narrowed_to_one_role()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design, pay: new { amount = 1760m, currency = "USD" });

        foreach (var role in RoleCodes.All)
        {
            var list = await OkAsync<SalariesResponse>(Client.GetAsync($"/api/company/salaries?role={role}&pageSize=100", superAdmin.AccessToken));
            list.Rows.Items.ShouldAllBe(r => r.Role == role);
            var year = await OkAsync<SalaryYearResponse>(Client.GetAsync($"/api/company/salaries/year?role={role}", superAdmin.AccessToken));
            year.Rows.ShouldAllBe(r => r.Role == role);
        }

        await (await Client.GetAsync("/api/company/salaries?role=boss", superAdmin.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task Salaries_need_salary_view_and_never_show_a_future_month()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, admin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);

        await (await Client.GetAsync("/api/company/salaries", admin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.GetAsync("/api/company/salaries?month=2099-01", superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.SalaryMonthInFuture);
        await (await Client.GetAsync("/api/company/salaries?month=June", superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.PostJsonAsync($"/api/employees/{admin.User.Id}/hour-excuses",
                new { month = "2099-01", kind = "whole_month" }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ExcuseMonthInFuture);
        await (await Client.PostJsonAsync($"/api/employees/{admin.User.Id}/hour-excuses",
                new { month = "2026-06", kind = "days", days = new[] { "2026-07-01" } }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.PostJsonAsync($"/api/employees/{superAdmin.User.Id}/hour-excuses",
                new { month = "2026-06", kind = "whole_month" }, admin.AccessToken))
            .ShouldFailWithAsync(403, ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task From_November_2026_a_salary_is_paid_only_the_overtime_past_184_hours_and_projects_carry_no_premium()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var designer = await SalariedAsync(superAdmin, DomainCodes.Design);
        var project = await new ProjectTestSteps(_steps).CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        var work = new WorkEntryTestSteps(_steps);

        // November 2026 has 21 working days (7h required with the paid break; Beirut is UTC+2): 9 to 5 on each is 8h
        // logged, 1h of it overtime. With two 10-hour Saturdays: 188 counted, 41 of overtime, 4 past the 184.
        for (var day = new DateOnly(2026, 11, 1); day.Month == 11; day = day.AddDays(1))
        {
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                await work.InsertAsync(designer.User.Id, project.Id, $"{day:yyyy-MM-dd} 07:00:00", $"{day:yyyy-MM-dd} 15:00:00");
            }
        }

        await work.InsertAsync(designer.User.Id, project.Id, "2026-11-07 07:00:00", "2026-11-07 17:00:00");
        await work.InsertAsync(designer.User.Id, project.Id, "2026-11-14 07:00:00", "2026-11-14 17:00:00");

        var row = (await OkAsync<SalariesResponse>(Client.GetAsync($"/api/company/salaries?month=2026-11&search={designer.User.Email}", superAdmin.AccessToken)))
            .Rows.Items.ShouldHaveSingleItem();
        row.ShouldSatisfyAllConditions(
            r => r.OvertimeThresholdMinutes.ShouldBe(184 * 60),
            r => r.CountedMinutes.ShouldBe(188 * 60),
            r => r.OvertimeMinutes.ShouldBe(41 * 60),
            r => r.OvertimePaidMinutes.ShouldBe(4 * 60),
            // 4 hours at 9.57 (1,760 ÷ 184), × 1 (the seeded multiplier)
            r => r.OvertimePay.ShouldBe(38.28m));

        // the latest overtime is the one paid: an hour on each of the last four working days
        var detail = await OkAsync<SalaryDetailResponse>(Client.GetAsync($"/api/company/salaries/{designer.User.Id}?month=2026-11", superAdmin.AccessToken));
        detail.OvertimeWork.Sum(w => w.PaidMinutes).ShouldBe(4 * 60);
        detail.OvertimeWork.Where(w => w.PaidMinutes > 0).Select(w => w.Day).ShouldBe(
            [new(2026, 11, 25), new(2026, 11, 26), new(2026, 11, 27), new(2026, 11, 30)], ignoreOrder: true);

        // the project pays every hour at the hourly rate: no overtime premium
        var onProject = detail.Projects.ShouldHaveSingleItem();
        onProject.Pay.ShouldBe(Math.Round(188m * row.HourlyRate, 2, MidpointRounding.AwayFromZero));
    }
}
