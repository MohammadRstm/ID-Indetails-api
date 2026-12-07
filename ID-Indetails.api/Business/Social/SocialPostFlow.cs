using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Social;

/// <summary>What can be done to a post.</summary>
public enum SocialPostAction
{
    Change,
    Remove,
    Submit,
    Schedule,
    PublishNow,
    Return,
    Withdraw,
}

/// <summary>
/// The steps a social media post takes on its way out (docs/social-media.md, "Approval and scheduling"): what each
/// status allows, the times a post can be set for, and when a scheduled post has come too late to send. Pure.
/// </summary>
public static class SocialPostFlow
{
    /// <summary>How far ahead a post can be set.</summary>
    public const int MaxDaysAhead = 366;

    public const int ReturnNoteLength = 500;

    /// <summary>The most days one look at the calendar covers: two months.</summary>
    public const int MaxCalendarDays = 62;

    /// <summary>A time has to be at least this far off, so it hasn't passed by the time it is saved.</summary>
    public static readonly TimeSpan MinLead = TimeSpan.FromMinutes(1);

    public static bool Allows(SocialPostStatus status, SocialPostAction action) => action switch
    {
        SocialPostAction.Return => status == SocialPostStatus.AwaitingApproval,
        SocialPostAction.Withdraw => status is SocialPostStatus.AwaitingApproval or SocialPostStatus.Scheduled,
        SocialPostAction.Remove => status is SocialPostStatus.Draft or SocialPostStatus.Failed or SocialPostStatus.AwaitingApproval,
        // nothing of it has reached a platform, and it isn't going out this moment
        _ => status is SocialPostStatus.Draft or SocialPostStatus.Failed or SocialPostStatus.AwaitingApproval or SocialPostStatus.Scheduled,
    };

    public static RuleDenial? Check(SocialPostStatus status, SocialPostAction action)
        => Allows(status, action) ? null : RuleDenial.BusinessRule(ErrorCodes.SocialPostLocked, WhyNot(status, action));

    private static string WhyNot(SocialPostStatus status, SocialPostAction action) => (status, action) switch
    {
        (SocialPostStatus.Published or SocialPostStatus.PartlyPublished, _) => "This post is already out, so it can't be changed or removed here.",
        (SocialPostStatus.Publishing, _) => "This post is on its way out, so it can't be changed now.",
        (SocialPostStatus.Scheduled, SocialPostAction.Remove) => "This post is set to go out. Move it back to drafts before removing it.",
        (_, SocialPostAction.Return) => "This post isn't waiting for approval.",
        (_, SocialPostAction.Withdraw) => "This post isn't waiting to go out.",
        _ => "This post can't be changed now.",
    };

    /// <summary>The time a post is set for: not passed, and within the next year.</summary>
    public static RuleDenial? CheckTime(DateTime scheduledAt, DateTime now)
        => scheduledAt < now + MinLead ? RuleDenial.Invalid(ErrorCodes.ValidationFailed, "scheduledAt", "Choose a time that hasn't passed.")
            : scheduledAt > now.AddDays(MaxDaysAhead) ? RuleDenial.Invalid(ErrorCodes.ValidationFailed, "scheduledAt", "Choose a time within the next year.")
            : null;

    /// <summary>How many posts one request schedules with a notice.</summary>
    public const int MaxNoticePosts = 12;

    /// <summary>
    /// Whether a post can be scheduled with a notice, by someone who drafts and without an approval: a draft, one that
    /// waits, or one already scheduled that way. A post someone who publishes approved keeps the time they gave it.
    /// </summary>
    public static RuleDenial? CheckNotice(SocialPostStatus status, bool approved)
        => status == SocialPostStatus.Scheduled && approved
            ? RuleDenial.BusinessRule(ErrorCodes.SocialPostLocked, "This post was approved by someone who publishes, so its time is theirs to change.")
            : Check(status, SocialPostAction.Schedule);

    /// <summary>
    /// The time of a post scheduled with a notice: far enough off for whoever is told to move it back to drafts first.
    /// </summary>
    public static RuleDenial? CheckNoticeTime(DateTime scheduledAt, DateTime now, int leadMinutes)
        => scheduledAt < now.AddMinutes(leadMinutes)
            ? RuleDenial.Invalid(
                ErrorCodes.ValidationFailed, "scheduledAt",
                $"Choose a time at least {leadMinutes} minutes from now, so the people who are told can still stop it.")
            : CheckTime(scheduledAt, now);

    /// <summary>
    /// The status a post has once it is changed. A post that failed everywhere is a draft again, and a change by
    /// someone who doesn't publish takes a scheduled post back to whoever approves.
    /// </summary>
    public static SocialPostStatus AfterChange(SocialPostStatus status, bool callerPublishes) => status switch
    {
        SocialPostStatus.Failed => SocialPostStatus.Draft,
        SocialPostStatus.Scheduled when !callerPublishes => SocialPostStatus.AwaitingApproval,
        _ => status,
    };

    /// <summary>Whether a post in this status has to pass the checks at every save: it is waiting to go out.</summary>
    public static bool MustStayReady(SocialPostStatus status) => status is SocialPostStatus.AwaitingApproval or SocialPostStatus.Scheduled;

    /// <summary>
    /// A scheduled post found this long after its time (the server was down) isn't sent: nobody expects yesterday's
    /// post this afternoon.
    /// </summary>
    public static bool IsLate(DateTime scheduledAt, DateTime now, int lateAfterMinutes) => now - scheduledAt > TimeSpan.FromMinutes(lateAfterMinutes);

    /// <summary>When a post shows on the calendar: when it went out, or when it is set (or asked) to.</summary>
    public static DateTime? CalendarTime(SocialPostStatus status, DateTime? scheduledAt, DateTime? publishedAt)
        => status is SocialPostStatus.Published or SocialPostStatus.PartlyPublished or SocialPostStatus.Failed
            ? publishedAt ?? scheduledAt
            : scheduledAt;
}
