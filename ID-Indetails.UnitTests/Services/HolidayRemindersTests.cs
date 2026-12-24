using System.Text.Json;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Company.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Company.Implementation;
using ID_Indetails.api.Services.Notifications.Abstraction;
using Moq;
using Shouldly;

namespace ID_Indetails.UnitTests.Services;

/// <summary>Everyone is reminded of a company holiday 5 days and 1 day before it (decided 24 December 2026).</summary>
public class HolidayRemindersTests
{
    private static readonly DateOnly Holiday = new(2027, 5, 17);

    private readonly List<(NotificationDraft Draft, string Key, List<long> To)> _sent = [];

    private async Task RunAsync(DateTime companyNow, params CompanyHoliday[] holidays)
    {
        var repository = new Mock<IHolidayRepository>();
        repository.Setup(r => r.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync(holidays);

        var clock = new Mock<IClock>();
        clock.Setup(c => c.ToCompanyTime(It.IsAny<DateTime>())).Returns(companyNow);

        var sender = new Mock<INotificationSender>();
        sender.Setup(s => s.SuperAdminsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([1L]);
        sender.Setup(s => s.DomainMembersAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string domain, CancellationToken _) => [10L + DomainCodes.All.ToList().IndexOf(domain)]);
        sender.Setup(s => s.SendOnceAsync(It.IsAny<NotificationDraft>(), It.IsAny<string>(), It.IsAny<IEnumerable<long>>(), It.IsAny<CancellationToken>()))
            .Callback((NotificationDraft draft, string key, IEnumerable<long> to, CancellationToken _) => _sent.Add((draft, key, to.ToList())))
            .Returns(Task.CompletedTask);

        await new HolidayReminders(repository.Object, sender.Object, clock.Object).RunAsync();
    }

    private static CompanyHoliday Of(params DateOnly[] days)
        => new() { Id = 4, Name = "Eid al-Adha", Days = days.Select(d => new CompanyHolidayDay { Day = d }).ToList() };

    private static DateTime Morning(int daysBefore) => Holiday.AddDays(-daysBefore).ToDateTime(new TimeOnly(9, 0));

    private static JsonElement Payload(NotificationDraft draft) => JsonSerializer.SerializeToElement(draft.Payload, JsonSerializerOptions.Web);

    [Theory]
    [InlineData(5)]
    [InlineData(1)]
    public async Task Every_staff_member_is_reminded_five_days_and_one_day_before(int daysBefore)
    {
        await RunAsync(Morning(daysBefore), Of(Holiday, Holiday.AddDays(1)));

        var (draft, key, to) = _sent.ShouldHaveSingleItem();
        draft.Kind.ShouldBe(NotificationKinds.HolidaySoon);
        // nobody's action, and company-level: no actor to leave out, no domain to narrow it
        draft.ActorId.ShouldBeNull();
        draft.DomainCode.ShouldBeNull();
        draft.SubjectId.ShouldBe(4);
        key.ShouldBe($"holiday-soon-4-2027-05-17-{daysBefore}");
        to.ShouldBe([1, 10, 11, 12, 13, 14, 15], ignoreOrder: true);

        var payload = Payload(draft);
        payload.GetProperty("name").GetString().ShouldBe("Eid al-Adha");
        payload.GetProperty("daysLeft").GetInt32().ShouldBe(daysBefore);
        payload.GetProperty("firstDay").GetString().ShouldBe("2027-05-17");
        payload.GetProperty("lastDay").GetString().ShouldBe("2027-05-18");
        payload.GetProperty("startTime").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(4)]
    [InlineData(2)]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task No_other_day_reminds(int daysBefore)
    {
        await RunAsync(Morning(daysBefore), Of(Holiday, Holiday.AddDays(1)));
        _sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task Reminders_wait_for_nine_in_the_morning()
    {
        await RunAsync(Morning(1).AddMinutes(-1), Of(Holiday));
        _sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task Days_that_do_not_follow_each_other_are_reminded_separately()
    {
        var later = Holiday.AddDays(4);

        // the day before the first day is also five days before the later one
        await RunAsync(Morning(1), Of(Holiday, later));

        _sent.Select(s => s.Key).ShouldBe(["holiday-soon-4-2027-05-17-1", "holiday-soon-4-2027-05-21-5"], ignoreOrder: true);
        _sent.ShouldAllBe(s => Payload(s.Draft).GetProperty("days").GetArrayLength() == 1);
    }

    [Fact]
    public async Task A_holiday_that_starts_at_an_hour_says_so()
    {
        var holiday = Of(Holiday);
        holiday.Days[0].StartMinute = 13 * 60;

        await RunAsync(Morning(1), holiday);

        var payload = Payload(_sent.ShouldHaveSingleItem().Draft);
        payload.GetProperty("startTime").GetString().ShouldBe("13:00");
        payload.GetProperty("starts")[0].GetProperty("minute").GetInt32().ShouldBe(780);
    }
}
