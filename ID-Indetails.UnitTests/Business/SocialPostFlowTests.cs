using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class SocialPostFlowTests
{
    private static readonly DateTime Now = new(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc);

    private static readonly SocialPostStatus[] Statuses = Enum.GetValues<SocialPostStatus>();

    private static SocialPostStatus[] Allowing(SocialPostAction action) => Statuses.Where(s => SocialPostFlow.Allows(s, action)).ToArray();

    [Fact]
    public void A_post_can_be_changed_sent_or_given_a_time_until_it_starts_going_out()
    {
        SocialPostStatus[] notOut = [SocialPostStatus.Draft, SocialPostStatus.AwaitingApproval, SocialPostStatus.Scheduled, SocialPostStatus.Failed];

        Allowing(SocialPostAction.Change).ShouldBe(notOut, ignoreOrder: true);
        Allowing(SocialPostAction.Submit).ShouldBe(notOut, ignoreOrder: true);
        Allowing(SocialPostAction.Schedule).ShouldBe(notOut, ignoreOrder: true);
        Allowing(SocialPostAction.PublishNow).ShouldBe(notOut, ignoreOrder: true);
    }

    [Fact]
    public void A_scheduled_post_is_taken_back_before_it_is_removed()
    {
        Allowing(SocialPostAction.Remove).ShouldBe([SocialPostStatus.Draft, SocialPostStatus.AwaitingApproval, SocialPostStatus.Failed], ignoreOrder: true);
        Allowing(SocialPostAction.Withdraw).ShouldBe([SocialPostStatus.AwaitingApproval, SocialPostStatus.Scheduled], ignoreOrder: true);
        Allowing(SocialPostAction.Return).ShouldBe([SocialPostStatus.AwaitingApproval]);
    }

    [Theory]
    [InlineData(SocialPostStatus.Published, SocialPostAction.Change, "already out")]
    [InlineData(SocialPostStatus.PartlyPublished, SocialPostAction.Remove, "already out")]
    [InlineData(SocialPostStatus.Publishing, SocialPostAction.Schedule, "on its way out")]
    [InlineData(SocialPostStatus.Scheduled, SocialPostAction.Remove, "Move it back to drafts")]
    [InlineData(SocialPostStatus.Draft, SocialPostAction.Return, "isn't waiting for approval")]
    [InlineData(SocialPostStatus.Draft, SocialPostAction.Withdraw, "isn't waiting to go out")]
    public void A_refusal_says_why(SocialPostStatus status, SocialPostAction action, string words)
    {
        var denial = SocialPostFlow.Check(status, action);

        denial.ShouldNotBeNull();
        denial.Code.ShouldBe(ErrorCodes.SocialPostLocked);
        denial.Message.ShouldContain(words);
        SocialPostFlow.Check(SocialPostStatus.Draft, SocialPostAction.Change).ShouldBeNull();
    }

    [Fact]
    public void A_time_lies_ahead_and_within_a_year()
    {
        SocialPostFlow.CheckTime(Now.AddMinutes(5), Now).ShouldBeNull();
        SocialPostFlow.CheckTime(Now.AddDays(366), Now).ShouldBeNull();

        var passed = SocialPostFlow.CheckTime(Now.AddSeconds(30), Now);
        passed.ShouldNotBeNull();
        (passed.Code, passed.Field).ShouldBe((ErrorCodes.ValidationFailed, "scheduledAt"));
        SocialPostFlow.CheckTime(Now.AddHours(-1), Now).ShouldNotBeNull();
        SocialPostFlow.CheckTime(Now.AddDays(367), Now)!.Message.ShouldContain("within the next year");
    }

    [Fact]
    public void A_post_scheduled_with_a_notice_goes_out_no_sooner_than_whoever_is_told_can_stop_it()
    {
        SocialPostFlow.CheckNoticeTime(Now.AddMinutes(31), Now, 30).ShouldBeNull();
        var soon = SocialPostFlow.CheckNoticeTime(Now.AddMinutes(29), Now, 30)!;
        (soon.Field, soon.Message).ShouldBe(("scheduledAt", "Choose a time at least 30 minutes from now, so the people who are told can still stop it."));
        // and never past the year any post is held to
        SocialPostFlow.CheckNoticeTime(Now.AddDays(367), Now, 30)!.Message.ShouldContain("within the next year");
    }

    [Theory]
    [InlineData(SocialPostStatus.Draft, false, true)]
    [InlineData(SocialPostStatus.AwaitingApproval, false, true)]
    [InlineData(SocialPostStatus.Failed, false, true)]
    // one already scheduled this way is given another time freely
    [InlineData(SocialPostStatus.Scheduled, false, true)]
    // one someone who publishes approved keeps the time they gave it
    [InlineData(SocialPostStatus.Scheduled, true, false)]
    [InlineData(SocialPostStatus.Publishing, false, false)]
    [InlineData(SocialPostStatus.Published, false, false)]
    public void A_notice_schedules_what_nobody_who_publishes_has_approved(SocialPostStatus status, bool approved, bool allowed)
        => (SocialPostFlow.CheckNotice(status, approved) is null).ShouldBe(allowed);

    [Fact]
    public void A_change_by_someone_who_does_not_publish_takes_a_scheduled_post_back_for_approval()
    {
        SocialPostFlow.AfterChange(SocialPostStatus.Scheduled, callerPublishes: false).ShouldBe(SocialPostStatus.AwaitingApproval);
        SocialPostFlow.AfterChange(SocialPostStatus.Scheduled, callerPublishes: true).ShouldBe(SocialPostStatus.Scheduled);
        // a post that failed everywhere is a draft again, whoever changes it
        SocialPostFlow.AfterChange(SocialPostStatus.Failed, callerPublishes: true).ShouldBe(SocialPostStatus.Draft);
        SocialPostFlow.AfterChange(SocialPostStatus.Draft, callerPublishes: false).ShouldBe(SocialPostStatus.Draft);
        SocialPostFlow.AfterChange(SocialPostStatus.AwaitingApproval, callerPublishes: true).ShouldBe(SocialPostStatus.AwaitingApproval);
    }

    [Fact]
    public void Only_a_post_waiting_to_go_out_has_to_pass_the_checks_at_every_save()
    {
        Statuses.Where(SocialPostFlow.MustStayReady).ShouldBe([SocialPostStatus.AwaitingApproval, SocialPostStatus.Scheduled], ignoreOrder: true);
    }

    [Fact]
    public void A_post_found_more_than_its_allowance_after_its_time_is_late()
    {
        SocialPostFlow.IsLate(Now.AddMinutes(-59), Now, 60).ShouldBeFalse();
        SocialPostFlow.IsLate(Now.AddMinutes(-60), Now, 60).ShouldBeFalse();
        SocialPostFlow.IsLate(Now.AddMinutes(-61), Now, 60).ShouldBeTrue();
        SocialPostFlow.IsLate(Now.AddMinutes(1), Now, 60).ShouldBeFalse();
    }

    [Fact]
    public void The_calendar_puts_a_post_when_it_went_out_or_when_it_is_set_to()
    {
        var set = Now.AddDays(2);
        var wentOut = Now.AddDays(2).AddMinutes(1);

        SocialPostFlow.CalendarTime(SocialPostStatus.Scheduled, set, null).ShouldBe(set);
        SocialPostFlow.CalendarTime(SocialPostStatus.Published, set, wentOut).ShouldBe(wentOut);
        SocialPostFlow.CalendarTime(SocialPostStatus.Failed, set, null).ShouldBe(set);
        // a draft with no time asked for isn't on the calendar
        SocialPostFlow.CalendarTime(SocialPostStatus.Draft, null, null).ShouldBeNull();
        // a draft keeps the time it was taken back from
        SocialPostFlow.CalendarTime(SocialPostStatus.Draft, set, wentOut).ShouldBe(set);
    }
}
