using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.Notifications;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>The publishing API with a day's allowance of posts scheduled with a notice small enough to reach in a test.</summary>
public sealed class SocialNoticeApiFactory : ApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Social:Meta:Enabled", "true");
        builder.UseSetting("Social:Meta:AppId", "1000");
        builder.UseSetting("Social:Meta:AppSecret", "not a real secret");
        builder.UseSetting("Social:Meta:AccessToken", "not a real token");
        builder.UseSetting("Social:Meta:PageId", "111");
        builder.UseSetting("Social:Publishing:PublicBaseUrl", "https://hourline.test");
        builder.UseSetting("Social:Publishing:NoticePostsPerDay", "4");
    }
}

/// <summary>
/// Scheduling with a notice (docs/social-media.md, "Scheduling with a notice"): someone who drafts gives posts their
/// time without an approval, the area's own admins and the super admins are told, and any of them moves the posts
/// back to drafts.
/// </summary>
public class SocialNoticeTests : IClassFixture<SocialNoticeApiFactory>
{
    private const string Posts = "/api/social/posts";
    private const string Campaigns = "/api/social/campaigns";

    private readonly SocialNoticeApiFactory _api;
    private readonly AuthTestSteps _steps;
    private readonly SocialTestSteps _social;

    public SocialNoticeTests(SocialNoticeApiFactory api)
    {
        _api = api;
        _steps = new AuthTestSteps(api);
        _social = new SocialTestSteps(api, _steps);
        ((MemoryCache)api.Services.GetRequiredService<IMemoryCache>()).Clear();
        api.Meta.Reset();
    }

    private HttpClient Client => _steps.Client;

    private sealed record Setup(AuthResponse SuperAdmin, AuthResponse Staff, long Facebook);

    private async Task<Setup> ReadyAsync()
    {
        var (superAdmin, staff) = await _social.PeopleAsync();
        var connection = await (await Client.PostEmptyAsync("/api/social/connection/check", superAdmin.AccessToken)).ReadAsync<SocialConnectionResponse>();
        return new Setup(superAdmin, staff, connection.Accounts.Single(a => a is { Platform: SocialPlatform.Facebook, Status: SocialAccountStatus.Ok }).Id);
    }

    private static object Body(string caption, long facebook) => new
    {
        caption, media = Array.Empty<object>(), targets = new object[] { new { accountId = facebook, placement = "feed" } },
    };

    private async Task<SocialPostResponse> DraftAsync(Setup s, string caption)
    {
        var response = await Client.PostJsonAsync(Posts, Body(caption, s.Facebook), s.Staff.AccessToken);
        ((int)response.StatusCode).ShouldBe(201, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<SocialPostResponse>();
    }

    private async Task<SocialPostResponse> GetAsync(AuthResponse who, long id)
        => await (await Client.GetAsync($"{Posts}/{id}", who.AccessToken)).ReadAsync<SocialPostResponse>();

    private static object Schedule(params (long PostId, DateTime At)[] posts)
        => new { posts = posts.Select(p => new { postId = p.PostId, scheduledAt = p.At }).ToArray() };

    private async Task<List<NotificationResponse>> NotifiedAsync(AuthResponse person, string kind, string subjectType, long subjectId)
        => (await (await Client.GetAsync("/api/notifications?pageSize=100", person.AccessToken)).ReadAsync<PagedResponse<NotificationResponse>>()).Items
            .Where(n => n.Kind == kind && n.SubjectType == subjectType && n.SubjectId == subjectId).ToList();

    [Fact]
    public async Task Someone_who_drafts_schedules_posts_the_admins_are_told_once_and_nothing_goes_out_before_they_approve()
    {
        var s = await ReadyAsync();
        var first = await DraftAsync(s, "The stair hall, in oak.");
        var second = await DraftAsync(s, "The courtyard and its olive tree.");
        var tooSoon = await DraftAsync(s, "On the table this week.");
        var morning = DateTime.UtcNow.AddDays(2);

        var response = await Client.PostJsonAsync(
            $"{Posts}/schedule-with-notice",
            Schedule((first.Id, morning), (second.Id, morning.AddHours(3)), (tooSoon.Id, DateTime.UtcNow.AddMinutes(10)), (987_654_321, morning)),
            s.Staff.AccessToken);

        ((int)response.StatusCode).ShouldBe(200, await response.Content.ReadAsStringAsync());
        var outcome = await response.ReadAsync<SocialNoticeScheduleResponse>();
        outcome.Scheduled.ShouldBe([first.Id, second.Id]);
        // each post stands on its own: one too soon for anyone to stop it, and one that isn't there
        outcome.NotScheduled.Select(n => n.PostId).ShouldBe([tooSoon.Id, 987_654_321]);
        outcome.NotScheduled[0].Reason.ShouldContain("at least 30 minutes from now");

        var scheduled = await GetAsync(s.Staff, first.Id);
        (scheduled.Status, scheduled.ScheduledWithNotice).ShouldBe((SocialPostStatus.Scheduled, true));
        // nobody who publishes stands behind it: whoever asked is named instead
        scheduled.ApprovedBy.ShouldBeNull();
        scheduled.SubmittedBy!.Id.ShouldBe(s.Staff.User.Id);
        (await GetAsync(s.Staff, tooSoon.Id)).Status.ShouldBe(SocialPostStatus.Draft);
        var listed = await (await Client.GetAsync($"{Posts}?status=scheduled&pageSize=100", s.Staff.AccessToken)).ReadAsync<SocialPostsResponse>();
        listed.Items.Single(p => p.Id == second.Id).ScheduledWithNotice.ShouldBeTrue();

        // one notice for the lot, to whoever publishes; not to whoever asked
        var notice = (await NotifiedAsync(s.SuperAdmin, NotificationKinds.SocialPostsScheduledByProton, "social_post", first.Id)).ShouldHaveSingleItem();
        notice.Actor!.Id.ShouldBe(s.Staff.User.Id);
        notice.Payload!.Value.GetProperty("count").GetInt32().ShouldBe(2);
        notice.Payload.Value.GetProperty("postIds").EnumerateArray().Select(id => id.GetInt64()).ShouldBe([first.Id, second.Id]);
        (await NotifiedAsync(s.Staff, NotificationKinds.SocialPostsScheduledByProton, "social_post", first.Id)).ShouldBeEmpty();

        // dismissed: back to drafts, and whoever asked hears of it
        var dismissed = await Client.PostEmptyAsync($"{Posts}/{first.Id}/withdraw", s.SuperAdmin.AccessToken);
        (await dismissed.ReadAsync<SocialPostResponse>()).Status.ShouldBe(SocialPostStatus.Draft);
        (await NotifiedAsync(s.Staff, NotificationKinds.SocialPostReturned, "social_post", first.Id)).ShouldHaveSingleItem();

        // the one left isn't sent at its time: nobody who publishes approved it
        await using (var db = _api.Database.CreateContext())
        {
            await db.SocialPosts.Where(p => p.Id == second.Id).ExecuteUpdateAsync(set => set.SetProperty(p => p.ScheduledAt, DateTime.UtcNow.AddMinutes(-1)));
        }

        await _social.PublishDueAsync();
        (await GetAsync(s.Staff, second.Id)).Status.ShouldBe(SocialPostStatus.Scheduled);
        _api.Meta.Published.ShouldBeEmpty();

        // approved, it goes out at its time
        var approved = await (await Client.PostJsonAsync($"{Posts}/{second.Id}/schedule", new { scheduledAt = DateTime.UtcNow.AddMinutes(5) }, s.SuperAdmin.AccessToken))
            .ReadAsync<SocialPostResponse>();
        (approved.ScheduledWithNotice, approved.ApprovedBy!.Id).ShouldBe((false, s.SuperAdmin.User.Id));
        await using (var db = _api.Database.CreateContext())
        {
            await db.SocialPosts.Where(p => p.Id == second.Id).ExecuteUpdateAsync(set => set.SetProperty(p => p.ScheduledAt, DateTime.UtcNow.AddMinutes(-1)));
        }

        await _social.PublishDueAsync();
        (await GetAsync(s.Staff, second.Id)).Status.ShouldBe(SocialPostStatus.Published);
        _api.Meta.Published.ShouldHaveSingleItem().Caption.ShouldBe("The courtyard and its olive tree.");
    }

    [Fact]
    public async Task What_is_asked_is_checked_and_a_post_someone_who_publishes_approved_keeps_its_time()
    {
        var s = await ReadyAsync();
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(s.SuperAdmin, RoleCodes.Admin, DomainCodes.Design);
        var draft = await DraftAsync(s, "The facade at dusk.");
        var approved = await DraftAsync(s, "Approved by the owner.");
        var later = DateTime.UtcNow.AddDays(3);
        (await Client.PostJsonAsync($"{Posts}/{approved.Id}/schedule", new { scheduledAt = later }, s.SuperAdmin.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
        const string url = $"{Posts}/schedule-with-notice";

        await (await Client.PostJsonAsync(url, Schedule(), s.Staff.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.PostJsonAsync(url, Schedule((draft.Id, later), (draft.Id, later)), s.Staff.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.PostJsonAsync(url, Schedule(Enumerable.Range(1, 13).Select(i => ((long)i, later)).ToArray()), s.Staff.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.PostAsync(url, System.Net.Http.Json.JsonContent.Create(Schedule((draft.Id, later))))).ShouldFailWithAsync(401, ErrorCodes.Unauthenticated);
        await (await Client.PostJsonAsync(url, Schedule((draft.Id, later)), designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);

        // its time is theirs to change
        var kept = await (await Client.PostJsonAsync(url, Schedule((approved.Id, later.AddDays(1))), s.Staff.AccessToken)).ReadAsync<SocialNoticeScheduleResponse>();
        kept.Scheduled.ShouldBeEmpty();
        kept.NotScheduled.ShouldHaveSingleItem().Reason.ShouldContain("approved by someone who publishes");
        var after = await GetAsync(s.Staff, approved.Id);
        (after.ScheduledWithNotice, after.ApprovedBy!.Id).ShouldBe((false, s.SuperAdmin.User.Id));
        (await NotifiedAsync(s.SuperAdmin, NotificationKinds.SocialPostsScheduledByProton, "social_post", approved.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task One_person_schedules_only_so_many_posts_a_day_this_way()
    {
        var s = await ReadyAsync();
        var later = DateTime.UtcNow.AddDays(2);
        var drafts = new List<SocialPostResponse>();
        for (var i = 1; i <= 5; i++)
        {
            drafts.Add(await DraftAsync(s, $"Post {i} of a busy day."));
        }

        var four = await Client.PostJsonAsync($"{Posts}/schedule-with-notice", Schedule(drafts.Take(4).Select(d => (d.Id, later)).ToArray()), s.Staff.AccessToken);
        (await four.ReadAsync<SocialNoticeScheduleResponse>()).Scheduled.Count.ShouldBe(4);

        await (await Client.PostJsonAsync($"{Posts}/schedule-with-notice", Schedule((drafts[4].Id, later)), s.Staff.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.SocialNoticeLimit);
        (await GetAsync(s.Staff, drafts[4].Id)).Status.ShouldBe(SocialPostStatus.Draft);
    }

    [Fact]
    public async Task A_campaign_is_made_with_its_posts_scheduled_added_to_and_dismissed_whole()
    {
        var s = await ReadyAsync();
        var name = "Villa Hassan " + Guid.NewGuid().ToString("N")[..6];
        var day = DateTime.UtcNow.AddDays(2);

        var made = await Client.PostJsonAsync($"{Campaigns}/scheduled", new
        {
            campaign = new { name, brief = "A week on the villa." },
            posts = new object[]
            {
                new { post = Body("The gate and the drive.", s.Facebook), scheduledAt = day },
                new { post = Body("The terrace at noon.", s.Facebook), scheduledAt = day.AddDays(1) },
                new { post = Body("Still to be decided.", s.Facebook) },
            },
        }, s.Staff.AccessToken);

        ((int)made.StatusCode).ShouldBe(201, await made.Content.ReadAsStringAsync());
        var campaign = await made.ReadAsync<SocialScheduledCampaignResponse>();
        campaign.Name.ShouldBe(name);
        campaign.Scheduled.Count.ShouldBe(2);
        // the one with no time stays a draft, and is named
        campaign.NotScheduled.ShouldHaveSingleItem().Reason.ShouldContain("stays a draft");
        var notice = (await NotifiedAsync(s.SuperAdmin, NotificationKinds.SocialPostsScheduledByProton, "social_campaign", campaign.CampaignId)).ShouldHaveSingleItem();
        notice.Payload!.Value.GetProperty("campaign").GetString().ShouldBe(name);

        var added = await Client.PostJsonAsync($"{Campaigns}/{campaign.CampaignId}/scheduled-posts", new
        {
            posts = new object[] { new { post = Body("The stair, a week later.", s.Facebook), scheduledAt = day.AddDays(2) } },
        }, s.Staff.AccessToken);
        ((int)added.StatusCode).ShouldBe(201, await added.Content.ReadAsStringAsync());
        (await added.ReadAsync<SocialScheduledCampaignResponse>()).Scheduled.ShouldHaveSingleItem();
        var whole = await (await Client.GetAsync($"{Campaigns}/{campaign.CampaignId}", s.Staff.AccessToken)).ReadAsync<SocialCampaignResponse>();
        whole.Posts.Count(p => p.Status == SocialPostStatus.Scheduled).ShouldBe(3);

        // a viewer can't dismiss; whoever manages the area can, and every scheduled post goes back to drafts
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(s.SuperAdmin, RoleCodes.Admin, DomainCodes.Design);
        await (await Client.PostEmptyAsync($"{Campaigns}/{campaign.CampaignId}/withdraw", designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        var withdrawn = await (await Client.PostEmptyAsync($"{Campaigns}/{campaign.CampaignId}/withdraw", s.SuperAdmin.AccessToken)).ReadAsync<SocialWithdrawnResponse>();
        withdrawn.Moved.ShouldBe(3);
        var after = await (await Client.GetAsync($"{Campaigns}/{campaign.CampaignId}", s.Staff.AccessToken)).ReadAsync<SocialCampaignResponse>();
        after.Posts.ShouldAllBe(p => p.Status == SocialPostStatus.Draft);
        (await (await Client.PostEmptyAsync($"{Campaigns}/{campaign.CampaignId}/withdraw", s.SuperAdmin.AccessToken)).ReadAsync<SocialWithdrawnResponse>()).Moved.ShouldBe(0);
        await (await Client.PostEmptyAsync($"{Campaigns}/987654321/withdraw", s.SuperAdmin.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);
    }
}

/// <summary>Without Meta set up, nothing can be given a time this way either.</summary>
public class SocialNoticeUnconnectedTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Scheduling_with_a_notice_needs_the_connection()
    {
        var steps = new AuthTestSteps(api);
        var (_, staff) = await new SocialTestSteps(api, steps).PeopleAsync();

        await (await steps.Client.PostJsonAsync(
            "/api/social/posts/schedule-with-notice",
            new { posts = new[] { new { postId = 1, scheduledAt = DateTime.UtcNow.AddDays(1) } } },
            staff.AccessToken)).ShouldFailWithAsync(503, ErrorCodes.SocialNotConfigured);
    }
}
