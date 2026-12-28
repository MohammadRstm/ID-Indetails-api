using System.Globalization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.WorkEntries;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// A super admin refuses hours people logged (24 December 2026). The tests share one database and reopened months are
/// company-wide, so these use May 2025, which no other test logs in, and lock it again when they finish.
/// </summary>
public class WorkEntryRefusalTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const string Month = "2025-05";
    private const string Refusals = "/api/work-entries/refusals";

    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;
    private WorkEntryTestSteps Work => new(_steps);

    // Beirut is UTC+3 in May: 06:00 UTC on Monday 5 May is 09:00
    private static DateTime At(int hourUtc, int day = 5) => new(2025, 5, day, hourUtc, 0, 0, DateTimeKind.Utc);

    private async Task<(AuthResponse SuperAdmin, AuthResponse Designer, long ProjectId)> SetUpAsync()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, designer) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        await _steps.SetJoinedOnAsync(designer.User.Id, "2025-01-01");
        var project = await new ProjectTestSteps(_steps).CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        (await Client.PutJsonAsync($"/api/reopened-months/{Month}",
                new { openUntil = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), note = "" },
                superAdmin.AccessToken))
            .IsSuccessStatusCode.ShouldBeTrue();
        return (superAdmin, designer, project.Id);
    }

    private Task<HttpResponseMessage> LockAsync(AuthResponse superAdmin) => Client.DeleteAsync($"/api/reopened-months/{Month}", superAdmin.AccessToken);

    private static object Request(long userId, WorkEntryResponse log, DateTime from, DateTime to, bool allowRelog = false) => new
    {
        userId,
        logs = new[] { new { entryId = log.Id, startedAt = log.StartedAt, endedAt = log.EndedAt, parts = new[] { new { startedAt = from, endedAt = to } } } },
        reason = "Not on this project",
        allowRelog,
    };

    private Task<HttpResponseMessage> RefuseAsync(AuthResponse by, long userId, WorkEntryResponse log, DateTime from, DateTime to, bool allowRelog = false)
        => Client.PostJsonAsync(Refusals, Request(userId, log, from, to, allowRelog), by.AccessToken);

    private async Task<RefusedHoursResponse> RefusedAsync(AuthResponse by, long userId, WorkEntryResponse log, DateTime from, DateTime to, bool allowRelog = false)
    {
        var response = await RefuseAsync(by, userId, log, from, to, allowRelog);
        ((int)response.StatusCode).ShouldBe(201, await response.Content.ReadAsStringAsync());
        // the answer is the whole day: time refused, logged again and refused again is in it twice
        return (await response.ReadAsync<List<RefusedHoursResponse>>()).Where(r => r.StartedAt == from).MaxBy(r => r.Id).ShouldNotBeNull();
    }

    private async Task<MyDayResponse> DayAsync(AuthResponse person)
        => await (await Client.GetAsync("/api/me/day?date=2025-05-05", person.AccessToken)).ReadAsync<MyDayResponse>();

    private Task<long> NotificationsAsync(long recipientId, string kind)
        => _steps.ScalarAsync<long>("SELECT COUNT(*) FROM notifications WHERE recipient_id = @r AND kind = @k", ("@r", recipientId), ("@k", kind));

    [Fact]
    public async Task Part_of_a_log_is_refused_opened_logged_again_and_undone()
    {
        var (superAdmin, designer, projectId) = await SetUpAsync();
        var person = designer.User.Id;
        try
        {
            var log = await Work.LogAsync(designer.AccessToken, projectId, At(6), 300);

            // the effect first: an hour less counted, an hour more short
            var preview = await (await Client.PostJsonAsync($"{Refusals}/preview", Request(person, log, At(8), At(9)), superAdmin.AccessToken))
                .ReadAsync<RefusalPreviewResponse>();
            preview.RefusedMinutes.ShouldBe(60);
            preview.Before.DayMinutes.ShouldBe(300);
            preview.After.DayMinutes.ShouldBe(240);
            (preview.After.ShortMinutes - preview.Before.ShortMinutes).ShouldBe(60);
            preview.ExcuseGaveWay.ShouldBeFalse();
            (await DayAsync(designer)).LoggedMinutes.ShouldBe(300);

            var refused = await RefusedAsync(superAdmin, person, log, At(8), At(9));
            refused.Reason.ShouldBe("Not on this project");
            refused.RelogOpen.ShouldBeFalse();
            refused.LogEndedAt.ShouldBe(log.EndedAt);

            // the log keeps its first piece, the rest is a new one, and the project carries what is left
            var day = await DayAsync(designer);
            day.LoggedMinutes.ShouldBe(240);
            day.Entries.Select(e => (e.StartedAt, e.EndedAt)).ShouldBe([(At(6), At(8)), (At(9), At(11))]);
            day.Entries[0].Id.ShouldBe(log.Id);
            day.Refused.ShouldNotBeNull().ShouldHaveSingleItem().Id.ShouldBe(refused.Id);
            (await (await Client.GetAsync($"/api/me/projects/{projectId}/work", designer.AccessToken)).ReadAsync<MyProjectWorkResponse>())
                .TotalMinutes.ShouldBe(240);
            (await NotificationsAsync(person, NotificationKinds.HoursRefused)).ShouldBe(1);

            // blocked, by logging or by stretching the log over it
            await (await Work.TryLogAsync(designer.AccessToken, projectId, At(8), 30)).ShouldFailWithAsync(422, ErrorCodes.HoursRefused);
            await (await Client.PutJsonAsync($"/api/work-entries/{log.Id}",
                    new { projectId, description = "Longer", startedAt = At(6), endedAt = At(8).AddMinutes(30) }, designer.AccessToken))
                .ShouldFailWithAsync(422, ErrorCodes.HoursRefused);

            // opened: logged again, which whoever refused it hears of
            var opened = await (await Client.PostJsonAsync($"{Refusals}/open", new { userId = person, day = "2025-05-05" }, superAdmin.AccessToken))
                .ReadAsync<List<RefusedHoursResponse>>();
            opened.ShouldHaveSingleItem().RelogOpen.ShouldBeTrue();
            var again = await Work.LogAsync(designer.AccessToken, projectId, At(8), 60);
            (await DayAsync(designer)).LoggedMinutes.ShouldBe(300);
            (await NotificationsAsync(superAdmin.User.Id, NotificationKinds.RefusedHoursLogged)).ShouldBe(1);

            // the same time never counts twice
            await (await Client.DeleteAsync($"{Refusals}/{refused.Id}", superAdmin.AccessToken)).ShouldFailWithAsync(422, ErrorCodes.RefusedTimeLoggedAgain);
            (await Client.DeleteAsync($"/api/work-entries/{again.Id}", designer.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();

            (await Client.DeleteAsync($"{Refusals}/{refused.Id}", superAdmin.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
            day = await DayAsync(designer);
            day.LoggedMinutes.ShouldBe(300);
            day.Refused.ShouldNotBeNull().ShouldBeEmpty();
            (await NotificationsAsync(person, NotificationKinds.HoursRefusalChanged)).ShouldBe(2);
            await (await Client.DeleteAsync($"{Refusals}/{refused.Id}", superAdmin.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);
        }
        finally
        {
            await LockAsync(superAdmin);
        }
    }

    [Fact]
    public async Task A_whole_log_refused_is_not_the_person_s_to_restore()
    {
        var (superAdmin, designer, projectId) = await SetUpAsync();
        try
        {
            var log = await Work.LogAsync(designer.AccessToken, projectId, At(6), 120);
            await RefusedAsync(superAdmin, designer.User.Id, log, At(6), At(8), allowRelog: true);

            await (await Client.PostJsonAsync($"/api/work-entries/{log.Id}/restore", new { }, designer.AccessToken))
                .ShouldFailWithAsync(422, ErrorCodes.HoursRefused);

            // they may log it again at once, and that can be refused too
            var again = await Work.LogAsync(designer.AccessToken, projectId, At(6), 120);
            await RefusedAsync(superAdmin, designer.User.Id, again, At(6), At(8));
            await (await Work.TryLogAsync(designer.AccessToken, projectId, At(6), 60)).ShouldFailWithAsync(422, ErrorCodes.HoursRefused);
            (await DayAsync(designer)).LoggedMinutes.ShouldBe(0);
        }
        finally
        {
            await LockAsync(superAdmin);
        }
    }

    [Fact]
    public async Task A_log_changed_meanwhile_or_in_a_closed_month_is_not_refused()
    {
        var (superAdmin, designer, projectId) = await SetUpAsync();
        var person = designer.User.Id;
        try
        {
            var log = await Work.LogAsync(designer.AccessToken, projectId, At(6), 120);
            (await Client.PutJsonAsync($"/api/work-entries/{log.Id}",
                    new { projectId, description = "Shorter", startedAt = At(6), endedAt = At(7) }, designer.AccessToken))
                .IsSuccessStatusCode.ShouldBeTrue();
            await (await RefuseAsync(superAdmin, person, log, At(6), At(7))).ShouldFailWithAsync(422, ErrorCodes.HoursChanged);

            var nextDay = await Work.LogAsync(designer.AccessToken, projectId, At(6, day: 6), 120);
            await LockAsync(superAdmin);
            await (await RefuseAsync(superAdmin, person, nextDay, At(6, day: 6), At(7, day: 6))).ShouldFailWithAsync(422, ErrorCodes.MonthClosed);
        }
        finally
        {
            await LockAsync(superAdmin);
        }
    }

    [Fact]
    public async Task Only_super_admins_refuse_and_people_see_only_their_own_refused_hours()
    {
        var (superAdmin, designer, projectId) = await SetUpAsync();
        var (_, _, admin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var (_, _, colleague) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var person = designer.User.Id;
        try
        {
            var log = await Work.LogAsync(designer.AccessToken, projectId, At(6), 120);
            foreach (var other in new[] { admin, designer, colleague })
            {
                await (await RefuseAsync(other, person, log, At(6), At(7))).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
                await (await Client.PostJsonAsync($"{Refusals}/preview", Request(person, log, At(6), At(7)), other.AccessToken))
                    .ShouldFailWithAsync(403, ErrorCodes.Forbidden);
                await (await Client.PostJsonAsync($"{Refusals}/open", new { userId = person, day = "2025-05-05" }, other.AccessToken))
                    .ShouldFailWithAsync(403, ErrorCodes.Forbidden);
            }

            // nobody's own hours, whatever they hold
            await (await RefuseAsync(superAdmin, superAdmin.User.Id, log, At(6), At(7))).ShouldFailWithAsync(403, ErrorCodes.OwnHoursRefusal);
            // someone else's log under the wrong person
            await (await RefuseAsync(superAdmin, colleague.User.Id, log, At(6), At(7))).ShouldFailWithAsync(422, ErrorCodes.HoursChanged);

            var refused = await RefusedAsync(superAdmin, person, log, At(6), At(7));
            await (await Client.DeleteAsync($"{Refusals}/{refused.Id}", admin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);

            var list = $"{Refusals}?userId={person}&from=2025-05-05&to=2025-05-05";
            foreach (var reader in new[] { superAdmin, admin, designer })
            {
                (await (await Client.GetAsync(list, reader.AccessToken)).ReadAsync<List<RefusedHoursResponse>>())
                    .ShouldHaveSingleItem().Id.ShouldBe(refused.Id);
            }

            (await (await Client.GetAsync(list, colleague.AccessToken)).ReadAsync<List<RefusedHoursResponse>>()).ShouldBeEmpty();
        }
        finally
        {
            await LockAsync(superAdmin);
        }
    }

    [Fact]
    public async Task A_refusal_needs_a_reason_and_parts_of_the_log()
    {
        var (superAdmin, designer, projectId) = await SetUpAsync();
        try
        {
            var log = await Work.LogAsync(designer.AccessToken, projectId, At(6), 120);
            await (await RefuseAsync(superAdmin, designer.User.Id, log, At(7), At(9))).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
            await (await Client.PostJsonAsync(Refusals, new { userId = designer.User.Id, logs = Array.Empty<object>(), reason = " " }, superAdmin.AccessToken))
                .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
            (await DayAsync(designer)).LoggedMinutes.ShouldBe(120);
        }
        finally
        {
            await LockAsync(superAdmin);
        }
    }
}
