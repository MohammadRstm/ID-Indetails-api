using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.Company;
using ID_Indetails.api.DTO.Response.Notifications;
using ID_Indetails.api.DTO.Response.Payroll;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// Company holidays (decided 2 December 2026). Holidays are company-wide and a day belongs to one holiday, so each test
/// uses days no other test logs on: years far ahead, and August 2024, reopened only by the held-hours test. A holiday
/// can't be set before November 2026 through the API, so that test moves its holiday there in the database.
/// </summary>
public class HolidayTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const string ReopenedMonth = "2024-08";

    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;
    private ProjectTestSteps Projects => new(_steps);
    private WorkEntryTestSteps Work => new(_steps);

    private static DateOnly Today => WorkEntryTestSteps.CompanyDay(DateTime.UtcNow);

    private async Task<T> OkAsync<T>(Task<HttpResponseMessage> call)
    {
        var response = await call;
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<T>();
    }

    private Task<HolidayResponse> AddAsync(AuthResponse superAdmin, string name, params string[] days)
        => OkAsync<HolidayResponse>(Client.PostJsonAsync("/api/holidays", new { name, days }, superAdmin.AccessToken));

    private async Task<List<NotificationResponse>> HolidayNotificationsAsync(AuthResponse reader, long holidayId)
        => (await OkAsync<PagedResponse<NotificationResponse>>(Client.GetAsync("/api/notifications?pageSize=100", reader.AccessToken)))
            .Items.Where(n => n.SubjectType == "holiday" && n.SubjectId == holidayId).ToList();

    private Task<long> OvertimeMarkAsync(long entryId)
        => _steps.ScalarAsync<long>("SELECT time_off_overtime FROM work_entries WHERE id = @id", ("@id", entryId));

    [Fact]
    public async Task Super_admins_set_holidays_and_every_staff_member_reads_them()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, employee) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);

        var holiday = await AddAsync(superAdmin, "Founders' day", "2091-03-06", "2091-03-05");
        holiday.Days.ShouldBe([new(2091, 3, 5), new(2091, 3, 6)]);
        (await OkAsync<List<HolidayResponse>>(Client.GetAsync("/api/holidays?year=2091", employee.AccessToken)))
            .ShouldContain(h => h.Id == holiday.Id && h.Name == "Founders' day");

        // only those who set the working time set holidays
        ((int)(await Client.PostJsonAsync("/api/holidays", new { name = "Mine", days = new[] { "2091-04-02" } }, employee.AccessToken)).StatusCode)
            .ShouldBe(403);

        await (await Client.PostJsonAsync("/api/holidays", new { name = "Again", days = new[] { "2091-03-06" } }, superAdmin.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.HolidayDayTaken);
        await (await Client.PostJsonAsync("/api/holidays", new { name = "Too early", days = new[] { "2026-10-30" } }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.HolidayTooEarly);
        await (await Client.PostJsonAsync("/api/holidays", new { name = " ", days = new[] { "2091-04-02" } }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.PostJsonAsync("/api/holidays", new { name = "No days", days = Array.Empty<string>() }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);

        var changed = await OkAsync<HolidayResponse>(Client.PutJsonAsync($"/api/holidays/{holiday.Id}",
            new { name = "Founders' days", days = new[] { "2091-03-06", "2091-03-09" } }, superAdmin.AccessToken));
        changed.Name.ShouldBe("Founders' days");
        changed.Days.ShouldBe([new(2091, 3, 6), new(2091, 3, 9)]);

        (await Client.DeleteAsync($"/api/holidays/{holiday.Id}", superAdmin.AccessToken)).StatusCode.ShouldBe(System.Net.HttpStatusCode.NoContent);
        (await OkAsync<List<HolidayResponse>>(Client.GetAsync("/api/holidays?year=2091", employee.AccessToken)))
            .ShouldNotContain(h => h.Id == holiday.Id);
    }

    [Fact]
    public async Task Every_staff_member_is_told_when_a_holiday_is_added_changed_or_removed()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, designer) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var (_, _, siteAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Execution);

        var holiday = await AddAsync(superAdmin, "Harvest day", "2094-10-12", "2094-10-13");
        await OkAsync<HolidayResponse>(Client.PutJsonAsync($"/api/holidays/{holiday.Id}",
            new { name = "Harvest days", days = new[] { "2094-10-12", "2094-10-13", "2094-10-14" } }, superAdmin.AccessToken));
        (await Client.DeleteAsync($"/api/holidays/{holiday.Id}", superAdmin.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();

        foreach (var staff in new[] { designer, siteAdmin })
        {
            var told = await HolidayNotificationsAsync(staff, holiday.Id);
            told.Select(n => n.Kind).ShouldBe(
                new[] { NotificationKinds.HolidayRemoved, NotificationKinds.HolidayChanged, NotificationKinds.HolidayAdded }, ignoreOrder: true);
            var changed = told.Single(n => n.Kind == NotificationKinds.HolidayChanged).Payload!.Value;
            changed.GetProperty("name").GetString().ShouldBe("Harvest days");
            changed.GetProperty("firstDay").GetString().ShouldBe("2094-10-12");
            changed.GetProperty("lastDay").GetString().ShouldBe("2094-10-14");
        }

        // whoever made the change isn't told of it
        (await HolidayNotificationsAsync(superAdmin, holiday.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Hours_already_logged_on_a_new_holiday_become_overtime_and_go_back_when_it_goes()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, employee) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);

        // Tuesday 8 April 2092, 09:00 to 15:00 in Beirut
        await _steps.ExecuteAsync(
            "INSERT INTO work_entries (user_id, project_id, description, started_at, ended_at, created_at) " +
            "VALUES (@u, @p, 'Drawings', '2092-04-08 06:00:00', '2092-04-08 12:00:00', UTC_TIMESTAMP(3))",
            ("@u", employee.User.Id), ("@p", project.Id));
        var entryId = await _steps.ScalarAsync<long>("SELECT id FROM work_entries WHERE user_id = @u", ("@u", employee.User.Id));

        // the form says who it reaches before it is saved
        (await OkAsync<HolidayHoursResponse>(Client.GetAsync("/api/holidays/hours?days=2092-04-08", superAdmin.AccessToken))).People.ShouldBe(1);
        ((int)(await Client.GetAsync("/api/holidays/hours?days=2092-04-08", employee.AccessToken)).StatusCode).ShouldBe(403);

        var holiday = await AddAsync(superAdmin, "Spring holiday", "2092-04-08");
        (await OvertimeMarkAsync(entryId)).ShouldBe(1);

        (await Client.DeleteAsync($"/api/holidays/{holiday.Id}", superAdmin.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
        (await OvertimeMarkAsync(entryId)).ShouldBe(0);
    }

    [Fact]
    public async Task A_day_can_start_at_an_hour_and_only_hours_past_it_become_holiday_overtime()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, employee) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);

        // Thursday 10 April 2092 in Beirut: 09:00 to 12:00, then 14:00 to 16:00
        await _steps.ExecuteAsync(
            "INSERT INTO work_entries (user_id, project_id, description, started_at, ended_at, created_at) VALUES " +
            "(@u, @p, 'Morning', '2092-04-10 06:00:00', '2092-04-10 09:00:00', UTC_TIMESTAMP(3)), " +
            "(@u, @p, 'Afternoon', '2092-04-10 11:00:00', '2092-04-10 13:00:00', UTC_TIMESTAMP(3))",
            ("@u", employee.User.Id), ("@p", project.Id));
        var morning = await _steps.ScalarAsync<long>("SELECT id FROM work_entries WHERE user_id = @u AND description = 'Morning'", ("@u", employee.User.Id));
        var afternoon = await _steps.ScalarAsync<long>("SELECT id FROM work_entries WHERE user_id = @u AND description = 'Afternoon'", ("@u", employee.User.Id));

        // from 1 PM on the 10th, the whole 11th
        var holiday = await OkAsync<HolidayResponse>(Client.PostJsonAsync("/api/holidays",
            new { name = "Long weekend", days = new[] { "2092-04-10", "2092-04-11" }, starts = new[] { new { day = "2092-04-10", minute = 780 } } },
            superAdmin.AccessToken));
        holiday.Starts.ShouldBe([new HolidayStartResponse(new(2092, 4, 10), 780)]);
        (await OvertimeMarkAsync(morning)).ShouldBe(0);
        (await OvertimeMarkAsync(afternoon)).ShouldBe(1);

        // the whole day: the morning too; back to 1 PM: the morning is normal again
        await OkAsync<HolidayResponse>(Client.PutJsonAsync($"/api/holidays/{holiday.Id}",
            new { name = "Long weekend", days = new[] { "2092-04-10", "2092-04-11" } }, superAdmin.AccessToken));
        (await OvertimeMarkAsync(morning)).ShouldBe(1);
        await OkAsync<HolidayResponse>(Client.PutJsonAsync($"/api/holidays/{holiday.Id}",
            new { name = "Long weekend", days = new[] { "2092-04-10", "2092-04-11" }, starts = new[] { new { day = "2092-04-10", minute = 780 } } },
            superAdmin.AccessToken));
        (await OvertimeMarkAsync(morning)).ShouldBe(0);
        (await OvertimeMarkAsync(afternoon)).ShouldBe(1);

        // a start is on the quarter hour, on one of the holiday's days
        await (await Client.PostJsonAsync("/api/holidays",
                new { name = "Odd", days = new[] { "2092-05-06" }, starts = new[] { new { day = "2092-05-06", minute = 790 } } }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.PostJsonAsync("/api/holidays",
                new { name = "Elsewhere", days = new[] { "2092-05-06" }, starts = new[] { new { day = "2092-05-07", minute = 780 } } }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task Hours_on_a_holiday_wait_for_a_super_admin_and_the_day_expects_nothing()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, employee) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        await _steps.SetJoinedOnAsync(employee.User.Id, "2024-01-01");

        // Tuesday 13 August 2024 becomes a holiday; adding and removing another drops the cached holidays
        var holiday = await AddAsync(superAdmin, "Summer holiday", "2093-08-13");
        await _steps.ExecuteAsync("UPDATE company_holiday_days SET day = '2024-08-13' WHERE holiday_id = @id", ("@id", holiday.Id));
        var other = await AddAsync(superAdmin, "Cache", "2093-08-14");
        (await Client.DeleteAsync($"/api/holidays/{other.Id}", superAdmin.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
        try
        {
            (await Client.PutJsonAsync($"/api/reopened-months/{ReopenedMonth}",
                new { openUntil = Today.AddDays(7).ToString("yyyy-MM-dd"), note = "Catching up on hours" }, superAdmin.AccessToken))
                .IsSuccessStatusCode.ShouldBeTrue();

            var schedule = await OkAsync<MyScheduleResponse>(Client.GetAsync("/api/me/schedule?date=2024-08-13", employee.AccessToken));
            schedule.Day.IsWorkingDay.ShouldBeFalse();
            schedule.Day.Holiday.ShouldBe("Summer holiday");

            // Beirut is UTC+3 in August: 06:00 UTC is 09:00
            var held = await (await Work.TryLogAsync(employee.AccessToken, project.Id, new DateTime(2024, 8, 13, 6, 0, 0, DateTimeKind.Utc), 120))
                .ShouldFailWithAsync(422, ErrorCodes.TimeOffHoursHeld);
            held.Message.ShouldContain("holiday");
            var id = held.BlockedChangeId.ShouldNotBeNull();
            var asked = (await OkAsync<PagedResponse<NotificationResponse>>(Client.GetAsync("/api/notifications?pageSize=100", superAdmin.AccessToken)))
                .Items.Single(n => n.Kind == NotificationKinds.TimeOffHours && n.SubjectId == id);
            asked.Payload!.Value.GetProperty("holiday").GetString().ShouldBe("Summer holiday");

            // the next day takes hours as always
            await Work.LogAsync(employee.AccessToken, project.Id, new DateTime(2024, 8, 14, 6, 0, 0, DateTimeKind.Utc), 120);

            // approved as overtime, every minute is overtime
            (await Client.PostJsonAsync($"/api/blocked-changes/{id}/force", new { asOvertime = true }, superAdmin.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
            (await _steps.ScalarAsync<long>("SELECT COUNT(*) FROM work_entries WHERE user_id = @u AND time_off_overtime = 1", ("@u", employee.User.Id)))
                .ShouldBe(1);

            // a holiday is paid already: it isn't excused by hand too
            await (await Client.PostJsonAsync($"/api/employees/{employee.User.Id}/hour-excuses",
                    new { month = ReopenedMonth, kind = "days", days = new[] { "2024-08-13" }, isPaid = true }, superAdmin.AccessToken))
                .ShouldFailWithAsync(422, ErrorCodes.ExcuseOnHoliday);
        }
        finally
        {
            await Client.DeleteAsync($"/api/reopened-months/{ReopenedMonth}", superAdmin.AccessToken);
            await Client.DeleteAsync($"/api/holidays/{holiday.Id}", superAdmin.AccessToken);
        }
    }
}
