using System.Text.Json;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.Notifications;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Company.Abstraction;
using ID_Indetails.api.Services.Realtime.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// A post's way out: approval, the time it is set for, the calendar, and what its people hear
/// (docs/social-media.md, "Approval and scheduling", "The calendar" and "Notifications").
/// </summary>
public class SocialSchedulingTests : IClassFixture<SocialPublishingApiFactory>
{
    private const string Posts = "/api/social/posts";
    private const string Calendar = "/api/social/calendar";

    private readonly SocialPublishingApiFactory _api;
    private readonly AuthTestSteps _steps;
    private readonly SocialTestSteps _social;

    public SocialSchedulingTests(SocialPublishingApiFactory api)
    {
        _api = api;
        _steps = new AuthTestSteps(api);
        _social = new SocialTestSteps(api, _steps);
        ((MemoryCache)api.Services.GetRequiredService<IMemoryCache>()).Clear();
        api.Meta.Reset();
    }

    private HttpClient Client => _steps.Client;

    private FakeMeta Meta => _api.Meta;

    private sealed record Setup(AuthResponse SuperAdmin, AuthResponse Staff, long Facebook, long Instagram);

    private async Task<Setup> ReadyAsync()
    {
        var (superAdmin, staff) = await _social.PeopleAsync();
        var connection = await (await Client.PostEmptyAsync("/api/social/connection/check", superAdmin.AccessToken)).ReadAsync<SocialConnectionResponse>();
        return new Setup(
            superAdmin, staff,
            connection.Accounts.Single(a => a is { Platform: SocialPlatform.Facebook, Status: SocialAccountStatus.Ok }).Id,
            connection.Accounts.Single(a => a is { Platform: SocialPlatform.Instagram, Status: SocialAccountStatus.Ok }).Id);
    }

    private static object Text(string caption, long account) => new
    {
        caption,
        media = Array.Empty<object>(),
        targets = new object[] { new { accountId = account, placement = "feed" } },
    };

    private async Task<SocialPostResponse> OkAsync(Task<HttpResponseMessage> call)
    {
        var response = await call;
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<SocialPostResponse>();
    }

    private Task<SocialPostResponse> DraftAsync(AuthResponse who, string caption, long account)
        => OkAsync(Client.PostJsonAsync(Posts, Text(caption, account), who.AccessToken));

    private Task<SocialPostResponse> GetAsync(AuthResponse who, long id) => OkAsync(Client.GetAsync($"{Posts}/{id}", who.AccessToken));

    private Task<SocialPostResponse> ScheduleAsync(AuthResponse who, long id, DateTime at)
        => OkAsync(Client.PostJsonAsync($"{Posts}/{id}/schedule", new { scheduledAt = at }, who.AccessToken));

    private Task<SocialPostResponse> SubmitAsync(AuthResponse who, long id, DateTime? at = null)
        => OkAsync(Client.PostJsonAsync($"{Posts}/{id}/submit", new { scheduledAt = at }, who.AccessToken));

    private async Task<List<NotificationResponse>> NotifiedAsync(AuthResponse person, string kind, long postId)
    {
        var response = await Client.GetAsync("/api/notifications?pageSize=100", person.AccessToken);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return (await response.ReadAsync<PagedResponse<NotificationResponse>>()).Items
            .Where(n => n.Kind == kind && n.SubjectType == "social_post" && n.SubjectId == postId).ToList();
    }

    /// <summary>As when its time has come: the post was set for <paramref name="ago"/> before now.</summary>
    private async Task ItsTimeWasAsync(long postId, TimeSpan ago)
    {
        // worked out here: left inside the query, the span of time would be sent to the database as a date
        DateTime? at = DateTime.UtcNow - ago;
        await using var db = _api.Database.CreateContext();
        await db.SocialPosts.Where(p => p.Id == postId).ExecuteUpdateAsync(set => set.SetProperty(p => p.ScheduledAt, at));
    }

    private static DateTime In(TimeSpan time) => DateTime.UtcNow.Add(time);

    [Fact]
    public async Task A_post_is_sent_for_approval_given_its_time_and_goes_out_then()
    {
        var s = await ReadyAsync();
        var draft = await DraftAsync(s.Staff, "Open house on Saturday.", s.Facebook);
        (draft.CanSubmit, draft.CanSchedule, draft.CanPublish).ShouldBe((true, false, false));
        var asked = In(TimeSpan.FromDays(1));

        var waiting = await SubmitAsync(s.Staff, draft.Id, asked);

        waiting.Status.ShouldBe(SocialPostStatus.AwaitingApproval);
        waiting.ScheduledAt!.Value.ShouldBe(asked, TimeSpan.FromMilliseconds(1));
        waiting.SubmittedBy!.Id.ShouldBe(s.Staff.User.Id);
        (waiting.CanEdit, waiting.CanWithdraw, waiting.CanSchedule, waiting.CanReturn).ShouldBe((true, true, false, false));
        var told = (await NotifiedAsync(s.SuperAdmin, NotificationKinds.SocialPostSubmitted, draft.Id)).ShouldHaveSingleItem();
        told.Actor!.Id.ShouldBe(s.Staff.User.Id);
        told.Payload!.Value.GetProperty("where").GetString().ShouldBe("Facebook post");
        told.Payload.Value.GetProperty("changed").GetBoolean().ShouldBeFalse();
        // whoever sent it isn't told of their own doing, and drafting isn't approving
        (await NotifiedAsync(s.Staff, NotificationKinds.SocialPostSubmitted, draft.Id)).ShouldBeEmpty();
        await (await Client.PostJsonAsync($"{Posts}/{draft.Id}/schedule", new { scheduledAt = asked }, s.Staff.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        var seen = await GetAsync(s.SuperAdmin, draft.Id);
        (seen.CanSchedule, seen.CanReturn, seen.CanPublish).ShouldBe((true, true, true));

        var time = In(TimeSpan.FromHours(2));
        var scheduled = await ScheduleAsync(s.SuperAdmin, draft.Id, time);

        scheduled.Status.ShouldBe(SocialPostStatus.Scheduled);
        scheduled.ScheduledAt!.Value.ShouldBe(time, TimeSpan.FromMilliseconds(1));
        scheduled.ApprovedBy!.Id.ShouldBe(s.SuperAdmin.User.Id);
        var approved = (await NotifiedAsync(s.Staff, NotificationKinds.SocialPostApproved, draft.Id)).ShouldHaveSingleItem();
        approved.Payload!.Value.GetProperty("time").GetString()!.Length.ShouldBe(5);
        approved.Payload.Value.GetProperty("day").GetString().ShouldNotBeNull();

        // not before its time
        await _social.PublishDueAsync();
        Meta.Published.ShouldBeEmpty();
        (await GetAsync(s.Staff, draft.Id)).Status.ShouldBe(SocialPostStatus.Scheduled);

        await ItsTimeWasAsync(draft.Id, TimeSpan.FromMinutes(1));
        await _social.PublishDueAsync();

        (await GetAsync(s.Staff, draft.Id)).Status.ShouldBe(SocialPostStatus.Published);
        Meta.Published.ShouldHaveSingleItem().Caption.ShouldBe("Open house on Saturday.");
        // it went out on its own, so everyone behind it hears
        var published = (await NotifiedAsync(s.Staff, NotificationKinds.SocialPostPublished, draft.Id)).ShouldHaveSingleItem();
        published.Payload!.Value.GetProperty("platforms").GetString().ShouldBe("Facebook");
        (await NotifiedAsync(s.SuperAdmin, NotificationKinds.SocialPostPublished, draft.Id)).ShouldHaveSingleItem();
        // the area's open pages were told to load again
        _api.Live.SentTo(s.Staff.User.Id, LiveSignals.Social).ShouldNotBeEmpty();
        _api.Live.SentTo(s.SuperAdmin.User.Id, LiveSignals.Social).ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Whoever_sends_a_post_out_now_is_not_told_it_worked_and_everyone_is_told_when_it_fails()
    {
        var s = await ReadyAsync();
        var worked = await DraftAsync(s.Staff, "It worked.", s.Facebook);
        await SubmitAsync(s.Staff, worked.Id);
        await OkAsync(Client.PostEmptyAsync($"{Posts}/{worked.Id}/publish", s.SuperAdmin.AccessToken));
        (await NotifiedAsync(s.Staff, NotificationKinds.SocialPostApproved, worked.Id)).ShouldHaveSingleItem()
            .Payload!.Value.GetProperty("day").ValueKind.ShouldBe(JsonValueKind.Null);

        await _social.PublishDueAsync();

        (await NotifiedAsync(s.Staff, NotificationKinds.SocialPostPublished, worked.Id)).ShouldHaveSingleItem();
        (await NotifiedAsync(s.SuperAdmin, NotificationKinds.SocialPostPublished, worked.Id)).ShouldBeEmpty();

        var failed = await DraftAsync(s.Staff, "It failed.", s.Facebook);
        Meta.Refuses.Add(nameof(IMetaClient.AddPagePostAsync));
        await OkAsync(Client.PostEmptyAsync($"{Posts}/{failed.Id}/publish", s.SuperAdmin.AccessToken));
        await _social.PublishDueAsync();

        var told = (await NotifiedAsync(s.SuperAdmin, NotificationKinds.SocialPostFailed, failed.Id)).ShouldHaveSingleItem();
        told.Payload!.Value.GetProperty("partly").GetBoolean().ShouldBeFalse();
        told.Payload.Value.GetProperty("where").GetString().ShouldBe("Facebook post");
        (await NotifiedAsync(s.Staff, NotificationKinds.SocialPostFailed, failed.Id)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_post_sent_back_is_a_draft_again_and_its_writer_reads_why()
    {
        var s = await ReadyAsync();
        var draft = await DraftAsync(s.Staff, "Open house on Saturday.", s.Facebook);
        await (await Client.PostJsonAsync($"{Posts}/{draft.Id}/return", new { note = "Too early" }, s.SuperAdmin.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.SocialPostLocked);
        await SubmitAsync(s.Staff, draft.Id);
        await (await Client.PostJsonAsync($"{Posts}/{draft.Id}/return", new { note = "Mine" }, s.Staff.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.PostJsonAsync($"{Posts}/{draft.Id}/return", new { note = new string('x', 501) }, s.SuperAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);

        var back = await OkAsync(Client.PostJsonAsync($"{Posts}/{draft.Id}/return", new { note = "  Name the street, please.  " }, s.SuperAdmin.AccessToken));

        back.Status.ShouldBe(SocialPostStatus.Draft);
        var told = (await NotifiedAsync(s.Staff, NotificationKinds.SocialPostReturned, draft.Id)).ShouldHaveSingleItem();
        told.Payload!.Value.GetProperty("note").GetString().ShouldBe("Name the street, please.");
        told.Actor!.Id.ShouldBe(s.SuperAdmin.User.Id);
        (await GetAsync(s.Staff, draft.Id)).CanSubmit.ShouldBeTrue();
    }

    [Fact]
    public async Task A_scheduled_post_changed_by_its_writer_waits_for_approval_again()
    {
        var s = await ReadyAsync();
        var draft = await DraftAsync(s.Staff, "Open house on Saturday.", s.Facebook);
        var time = In(TimeSpan.FromHours(3));
        await ScheduleAsync(s.SuperAdmin, draft.Id, time);
        // nothing waited for approval, so nobody is told it was approved
        (await NotifiedAsync(s.Staff, NotificationKinds.SocialPostApproved, draft.Id)).ShouldBeEmpty();

        var changed = await OkAsync(Client.PutJsonAsync($"{Posts}/{draft.Id}", Text("Open house on Sunday.", s.Facebook), s.Staff.AccessToken));

        changed.Status.ShouldBe(SocialPostStatus.AwaitingApproval);
        changed.Caption.ShouldBe("Open house on Sunday.");
        changed.ScheduledAt!.Value.ShouldBe(time, TimeSpan.FromMilliseconds(1));
        (changed.ApprovedBy, changed.SubmittedBy!.Id).ShouldBe((null, s.Staff.User.Id));
        (await NotifiedAsync(s.SuperAdmin, NotificationKinds.SocialPostSubmitted, draft.Id)).ShouldHaveSingleItem()
            .Payload!.Value.GetProperty("changed").GetBoolean().ShouldBeTrue();
        await ItsTimeWasAsync(draft.Id, TimeSpan.FromMinutes(1));
        await _social.PublishDueAsync();
        Meta.Published.ShouldBeEmpty();

        // whoever publishes changes a scheduled post without it leaving the schedule
        await ScheduleAsync(s.SuperAdmin, draft.Id, time);
        var kept = await OkAsync(Client.PutJsonAsync($"{Posts}/{draft.Id}", Text("Open house on Sunday, 10 to 4.", s.Facebook), s.SuperAdmin.AccessToken));
        kept.Status.ShouldBe(SocialPostStatus.Scheduled);

        // a change that would stop it going out is refused, and nothing of it is kept
        var broken = await (await Client.PutJsonAsync($"{Posts}/{draft.Id}", Text("For Instagram, with no picture.", s.Instagram), s.Staff.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.SocialPostNotReady);
        broken.Message.ShouldContain("Instagram post needs at least one picture.");
        var still = await GetAsync(s.Staff, draft.Id);
        (still.Status, still.Caption).ShouldBe((SocialPostStatus.Scheduled, "Open house on Sunday, 10 to 4."));
        still.Targets.ShouldHaveSingleItem().Platform.ShouldBe(SocialPlatform.Facebook);
    }

    [Fact]
    public async Task A_time_lies_ahead_and_within_a_year()
    {
        var s = await ReadyAsync();
        var draft = await DraftAsync(s.Staff, "Open house on Saturday.", s.Facebook);

        var passed = await (await Client.PostJsonAsync($"{Posts}/{draft.Id}/schedule", new { scheduledAt = In(TimeSpan.FromHours(-1)) }, s.SuperAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        passed.Errors!.Keys.ShouldBe(["scheduledAt"]);
        await (await Client.PostJsonAsync($"{Posts}/{draft.Id}/schedule", new { scheduledAt = In(TimeSpan.FromDays(400)) }, s.SuperAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.PostJsonAsync($"{Posts}/{draft.Id}/schedule", new { }, s.SuperAdmin.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.PostJsonAsync($"{Posts}/{draft.Id}/submit", new { scheduledAt = In(TimeSpan.FromHours(-1)) }, s.Staff.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);

        (await GetAsync(s.Staff, draft.Id)).Status.ShouldBe(SocialPostStatus.Draft);
        // a post that fails the checks is neither sent for approval nor given a time
        var empty = await OkAsync(Client.PostJsonAsync(Posts, new { caption = "Nowhere to go." }, s.Staff.AccessToken));
        await (await Client.PostJsonAsync($"{Posts}/{empty.Id}/submit", new { }, s.Staff.AccessToken)).ShouldFailWithAsync(422, ErrorCodes.SocialPostNotReady);
        await (await Client.PostJsonAsync($"{Posts}/{empty.Id}/schedule", new { scheduledAt = In(TimeSpan.FromHours(1)) }, s.SuperAdmin.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.SocialPostNotReady);
    }

    [Fact]
    public async Task A_post_taken_back_is_not_sent()
    {
        var s = await ReadyAsync();
        var draft = await DraftAsync(s.Staff, "Open house on Saturday.", s.Facebook);
        await ScheduleAsync(s.SuperAdmin, draft.Id, In(TimeSpan.FromHours(3)));
        // a post set to go out is taken back before it is removed
        await (await Client.DeleteAsync($"{Posts}/{draft.Id}", s.Staff.AccessToken)).ShouldFailWithAsync(422, ErrorCodes.SocialPostLocked);

        var back = await OkAsync(Client.PostEmptyAsync($"{Posts}/{draft.Id}/withdraw", s.Staff.AccessToken));

        back.Status.ShouldBe(SocialPostStatus.Draft);
        back.ApprovedBy.ShouldBeNull();
        back.ScheduledAt.ShouldNotBeNull();
        await ItsTimeWasAsync(draft.Id, TimeSpan.FromMinutes(1));
        await _social.PublishDueAsync();
        Meta.Published.ShouldBeEmpty();
        (await GetAsync(s.Staff, draft.Id)).Status.ShouldBe(SocialPostStatus.Draft);
        await (await Client.PostEmptyAsync($"{Posts}/{draft.Id}/withdraw", s.Staff.AccessToken)).ShouldFailWithAsync(422, ErrorCodes.SocialPostLocked);
        ((int)(await Client.DeleteAsync($"{Posts}/{draft.Id}", s.Staff.AccessToken)).StatusCode).ShouldBe(204);
    }

    [Fact]
    public async Task A_post_found_too_long_after_its_time_is_missed_not_sent()
    {
        var s = await ReadyAsync();
        var draft = await DraftAsync(s.Staff, "Open house this morning.", s.Facebook);
        await SubmitAsync(s.Staff, draft.Id);
        await ScheduleAsync(s.SuperAdmin, draft.Id, In(TimeSpan.FromHours(3)));
        // the API was down over its time
        await ItsTimeWasAsync(draft.Id, TimeSpan.FromHours(2));

        await _social.PublishDueAsync();

        Meta.Published.ShouldBeEmpty();
        var missed = await GetAsync(s.SuperAdmin, draft.Id);
        missed.Status.ShouldBe(SocialPostStatus.Failed);
        var target = missed.Targets.ShouldHaveSingleItem();
        target.Status.ShouldBe(SocialTargetStatus.Missed);
        target.ErrorMessage!.ShouldContain("wasn't sent");
        missed.CanRetry.ShouldBeTrue();
        (await NotifiedAsync(s.Staff, NotificationKinds.SocialPostMissed, draft.Id)).ShouldHaveSingleItem();
        (await NotifiedAsync(s.SuperAdmin, NotificationKinds.SocialPostMissed, draft.Id)).ShouldHaveSingleItem();

        // it can still be sent, or given a new time
        await OkAsync(Client.PostEmptyAsync($"{Posts}/{draft.Id}/retry", s.SuperAdmin.AccessToken));
        await _social.PublishDueAsync();
        (await GetAsync(s.SuperAdmin, draft.Id)).Status.ShouldBe(SocialPostStatus.Published);
        Meta.Published.Count.ShouldBe(1);
    }

    [Fact]
    public async Task The_calendar_puts_each_post_on_its_company_day_with_the_holidays()
    {
        var s = await ReadyAsync();
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(s.SuperAdmin, RoleCodes.Admin, DomainCodes.Design);
        var clock = _api.Services.GetRequiredService<IClock>();
        var day = clock.CompanyToday.AddDays(150 + Random.Shared.Next(0, 150));
        await HolidayOnAsync(day);
        // 09:30 and 23:45 as the company's clocks show them, whatever UTC makes of the day
        var morning = await DraftAsync(s.Staff, "Morning post.", s.Facebook);
        await ScheduleAsync(s.SuperAdmin, morning.Id, clock.FromCompanyTime(day, (9 * 60) + 30));
        var night = await DraftAsync(s.Staff, "Late post.", s.Facebook);
        await SubmitAsync(s.Staff, night.Id, clock.FromCompanyTime(day, (23 * 60) + 45));
        var untimed = await DraftAsync(s.Staff, "No time yet.", s.Facebook);
        var nextDay = await DraftAsync(s.Staff, "The day after.", s.Facebook);
        await ScheduleAsync(s.SuperAdmin, nextDay.Id, clock.FromCompanyTime(day.AddDays(1), 5));

        var response = await Client.GetAsync($"{Calendar}?from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}", s.SuperAdmin.AccessToken);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        var calendar = await response.ReadAsync<SocialCalendarResponse>();

        var mine = calendar.Items.Where(i => i.Id == morning.Id || i.Id == night.Id || i.Id == untimed.Id || i.Id == nextDay.Id).ToList();
        mine.Select(i => (i.Id, i.Day, i.Time, i.Status)).ShouldBe(
        [
            (morning.Id, day, "09:30", SocialPostStatus.Scheduled),
            (night.Id, day, "23:45", SocialPostStatus.AwaitingApproval),
        ]);
        mine.ShouldAllBe(i => i.CanMove && i.Targets.Count == 1 && i.Pictures == 0);
        calendar.Holidays.ShouldContain(h => h.Day == day);
        (calendar.CanManage, calendar.CanPublish).ShouldBe((true, true));

        // someone who only looks can move nothing
        await GrantAsync(s.SuperAdmin, designAdmin, PermissionCodes.SocialView);
        var looked = await (await Client.GetAsync($"{Calendar}?from={day:yyyy-MM-dd}&to={day.AddDays(1):yyyy-MM-dd}", designAdmin.AccessToken)).ReadAsync<SocialCalendarResponse>();
        looked.Items.Where(i => i.Id == morning.Id || i.Id == nextDay.Id).Select(i => (i.Id, i.CanMove)).ShouldBe([(morning.Id, false), (nextDay.Id, false)]);

        await (await Client.GetAsync($"{Calendar}?from={day:yyyy-MM-dd}&to={day.AddDays(-1):yyyy-MM-dd}", s.Staff.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.GetAsync($"{Calendar}?from={day:yyyy-MM-dd}&to={day.AddDays(62):yyyy-MM-dd}", s.Staff.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.GetAsync(Calendar, s.Staff.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task The_calendar_is_for_the_social_media_area_only()
    {
        var s = await ReadyAsync();
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(s.SuperAdmin, RoleCodes.Admin, DomainCodes.Design);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var url = $"{Calendar}?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}";

        await (await Client.GetAsync(url)).ShouldFailWithAsync(401, ErrorCodes.Unauthenticated);
        await (await Client.GetAsync(url, designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.GetAsync($"{Calendar}/grid", designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        (await Client.GetAsync(url, s.Staff.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
    }

    [Fact]
    public async Task The_grid_shows_what_is_coming_to_instagram_then_what_is_out()
    {
        var s = await ReadyAsync();
        var pool = await _social.PictureAsync(s.Staff, "pool.jpg");
        object Picture(string caption, long account) => new
        {
            caption,
            media = new object[] { new { assetId = pool.Id } },
            targets = new object[] { new { accountId = account, placement = "feed" } },
        };
        var isOut = await OkAsync(Client.PostJsonAsync(Posts, Picture("Out on Instagram.", s.Instagram), s.Staff.AccessToken));
        await OkAsync(Client.PostEmptyAsync($"{Posts}/{isOut.Id}/publish", s.SuperAdmin.AccessToken));
        await _social.PublishDueAsync();
        var coming = await OkAsync(Client.PostJsonAsync(Posts, Picture("Coming to Instagram.", s.Instagram), s.Staff.AccessToken));
        await ScheduleAsync(s.SuperAdmin, coming.Id, In(TimeSpan.FromDays(2)));
        var facebookOnly = await OkAsync(Client.PostJsonAsync(Posts, Picture("Facebook only.", s.Facebook), s.Staff.AccessToken));
        await ScheduleAsync(s.SuperAdmin, facebookOnly.Id, In(TimeSpan.FromDays(2)));
        var draft = await OkAsync(Client.PostJsonAsync(Posts, Picture("Still a draft.", s.Instagram), s.Staff.AccessToken));

        var response = await Client.GetAsync($"{Calendar}/grid", s.Staff.AccessToken);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        var grid = await response.ReadAsync<SocialGridResponse>();

        grid.AccountName.ShouldBe("@idindetails");
        var upcoming = grid.Upcoming.Single(p => p.Id == coming.Id);
        (upcoming.Status, upcoming.Caption).ShouldBe((SocialPostStatus.Scheduled, "Coming to Instagram."));
        upcoming.ThumbnailUrl.ShouldNotBeNull();
        grid.Published.ShouldContain(p => p.Id == isOut.Id && p.ThumbnailUrl != null);
        var all = grid.Upcoming.Concat(grid.Published).Select(p => p.Id).ToList();
        all.ShouldNotContain(facebookOnly.Id);
        all.ShouldNotContain(draft.Id);
    }

    [Fact]
    public async Task The_daily_look_tells_whoever_publishes_once_a_day_that_the_connection_needs_attention()
    {
        var s = await ReadyAsync();

        async Task<int> LookAsync()
        {
            await using var scope = _api.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<ISocialConnectionWatch>().CheckAsync();
        }

        async Task<int> ToldAsync(AuthResponse person)
        {
            var notifications = await (await Client.GetAsync("/api/notifications?pageSize=100", person.AccessToken)).ReadAsync<PagedResponse<NotificationResponse>>();
            return notifications.Items.Count(n => n.Kind == NotificationKinds.SocialConnectionProblem);
        }

        (await LookAsync()).ShouldBe(0);
        (await ToldAsync(s.SuperAdmin)).ShouldBe(0);

        Meta.Token = new(false, [], null);
        (await LookAsync()).ShouldBeGreaterThan(0);
        (await LookAsync()).ShouldBeGreaterThan(0);

        (await ToldAsync(s.SuperAdmin)).ShouldBe(1);
        // drafting isn't publishing: it isn't theirs to fix
        (await ToldAsync(s.Staff)).ShouldBe(0);

        // Meta out of reach teaches nothing, and tells nobody
        Meta.Down = true;
        (await LookAsync()).ShouldBe(0);
    }

    private async Task GrantAsync(AuthResponse superAdmin, AuthResponse person, string permission)
    {
        var grant = await Client.PutJsonAsync(
            $"/api/users/{person.User.Id}/permissions",
            new { changes = new[] { new { code = permission, action = "grant", reason = "Integration test" } } },
            superAdmin.AccessToken);
        grant.IsSuccessStatusCode.ShouldBeTrue(await grant.Content.ReadAsStringAsync());
    }

    /// <summary>Makes <paramref name="day"/> a company holiday, unless another test already did.</summary>
    private async Task HolidayOnAsync(DateOnly day)
    {
        await using var db = _api.Database.CreateContext();
        if (!await db.CompanyHolidayDays.AnyAsync(d => d.Day == day))
        {
            db.CompanyHolidays.Add(new CompanyHoliday { Name = "Founders' day", CreatedAt = DateTime.UtcNow, Days = [new CompanyHolidayDay { Day = day }] });
            await db.SaveChangesAsync();
        }

        _api.Services.GetRequiredService<IHolidayCalendar>().Forget();
    }
}
