using ID_Indetails.api.Business.WorkEntries;
using ID_Indetails.api.Constants;
using Shouldly;
using Stretch = ID_Indetails.api.Business.WorkEntries.RefusalRules.Stretch;

namespace ID_Indetails.UnitTests.Business;

public class RefusalRulesTests
{
    private static readonly Stretch Log = Part(9, 0, 14, 0);

    private static Stretch Part(int fromHour, int fromMinute, int toHour, int toMinute)
        => new(new(2026, 12, 7, fromHour, fromMinute, 0, DateTimeKind.Utc), new(2026, 12, 7, toHour, toMinute, 0, DateTimeKind.Utc));

    [Fact]
    public void A_part_in_the_middle_leaves_the_log_in_two_pieces()
    {
        var cut = RefusalRules.Split(Log, [Part(11, 0, 12, 0)]);

        cut.Kept.ShouldBe([Part(9, 0, 11, 0), Part(12, 0, 14, 0)]);
        cut.Refused.ShouldBe([Part(11, 0, 12, 0)]);
    }

    [Fact]
    public void Parts_at_the_ends_leave_what_is_between_them()
        => RefusalRules.Split(Log, [Part(13, 0, 14, 0), Part(9, 0, 9, 30)]).Kept.ShouldBe([Part(9, 30, 13, 0)]);

    [Fact]
    public void Refusing_the_whole_log_keeps_nothing()
    {
        var cut = RefusalRules.Split(Log, [Log]);

        cut.Kept.ShouldBeEmpty();
        cut.Refused.ShouldBe([Log]);
    }

    [Fact]
    public void Parts_that_touch_are_one()
        => RefusalRules.Split(Log, [Part(10, 0, 11, 0), Part(9, 0, 10, 0)]).Refused.ShouldBe([Part(9, 0, 11, 0)]);

    [Fact]
    public void Every_piece_kept_or_refused_is_at_least_five_minutes()
    {
        RefusalRules.CheckParts(Log, Log, [Part(9, 5, 10, 0)]).ShouldBeNull();
        RefusalRules.CheckParts(Log, Log, [Part(9, 4, 10, 0)])!.Code.ShouldBe(ErrorCodes.ValidationFailed);
        RefusalRules.CheckParts(Log, Log, [Part(10, 0, 10, 4)])!.Code.ShouldBe(ErrorCodes.ValidationFailed);
        RefusalRules.CheckParts(Log, Log, [Part(9, 0, 10, 0), Part(10, 3, 11, 0)])!.Code.ShouldBe(ErrorCodes.ValidationFailed);
    }

    [Fact]
    public void Parts_stay_inside_the_log_and_apart()
    {
        RefusalRules.CheckParts(Log, Log, [])!.Code.ShouldBe(ErrorCodes.ValidationFailed);
        RefusalRules.CheckParts(Log, Log, [Part(8, 30, 10, 0)])!.Code.ShouldBe(ErrorCodes.ValidationFailed);
        RefusalRules.CheckParts(Log, Log, [Part(9, 0, 11, 0), Part(10, 0, 12, 0)])!.Code.ShouldBe(ErrorCodes.ValidationFailed);
    }

    [Fact]
    public void A_log_changed_since_it_was_seen_is_not_refused()
        => RefusalRules.CheckParts(Log, Part(9, 0, 13, 0), [Part(9, 0, 10, 0)])!.Code.ShouldBe(ErrorCodes.HoursChanged);

    [Fact]
    public void Blocked_time_takes_no_work_but_the_time_around_it_does()
    {
        static WorkEntryRules.Span Work(Stretch at) => new(0, at.Start, at.End, "Villa");
        IReadOnlyList<Stretch> blocked = [Part(11, 0, 12, 0)];

        RefusalRules.CheckRefusedTime([Work(Part(9, 0, 11, 0)), Work(Part(12, 0, 13, 0))], blocked).ShouldBeNull();
        RefusalRules.CheckRefusedTime([Work(Part(11, 30, 13, 0))], blocked)!.Code.ShouldBe(ErrorCodes.HoursRefused);
    }

    [Fact]
    public void Nobody_refuses_their_own_hours()
    {
        RefusalRules.CheckPerson(1, 2).ShouldBeNull();
        RefusalRules.CheckPerson(1, 1)!.Code.ShouldBe(ErrorCodes.OwnHoursRefusal);
    }

    [Fact]
    public void Hours_logged_again_since_keep_the_refusal()
    {
        RefusalRules.CheckUndo(loggedAgain: false).ShouldBeNull();
        RefusalRules.CheckUndo(loggedAgain: true)!.Code.ShouldBe(ErrorCodes.RefusedTimeLoggedAgain);
    }
}
