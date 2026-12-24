using System.Globalization;
using ID_Indetails.api.Business.Company;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Repositories.Company.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Company.Abstraction;
using ID_Indetails.api.Services.Notifications.Abstraction;

namespace ID_Indetails.api.Services.Company.Implementation;

/// <summary>
/// Reminds every active staff member of a company holiday <see cref="HolidayRules.ReminderDays"/> days before it, from
/// <see cref="RemindFromHour"/>. Days that don't follow each other are reminded separately. Each reminder is keyed by the
/// day it is about, so it goes once, and a holiday moved to other days is reminded again.
/// </summary>
public sealed class HolidayReminders(IHolidayRepository holidays, INotificationSender sender, IClock clock) : IHolidayReminders
{
    /// <summary>The reminders wait for the working morning, so nobody's phone rings at midnight.</summary>
    public const int RemindFromHour = 9;

    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.ToCompanyTime(clock.UtcNow);
        if (now.Hour < RemindFromHour)
        {
            return;
        }

        var today = DateOnly.FromDateTime(now);
        var due = (await holidays.ListAsync(cancellationToken))
            .SelectMany(h => HolidayRules.ReminderDays.Select(daysLeft =>
                (Holiday: h, DaysLeft: daysLeft, Days: HolidayRules.StretchFrom(today.AddDays(daysLeft), h.Days.Select(d => d.Day).ToHashSet()))))
            .Where(r => r.Days.Count > 0)
            .ToList();
        if (due.Count == 0)
        {
            return;
        }

        var staff = await sender.StaffAsync(cancellationToken);
        foreach (var (holiday, daysLeft, days) in due)
        {
            var starts = holiday.Days.Where(d => d.StartMinute is not null && days.Contains(d.Day)).OrderBy(d => d.Day).ToList();
            var firstStart = starts.FirstOrDefault(d => d.Day == days[0])?.StartMinute;
            await sender.SendOnceAsync(
                new NotificationDraft(NotificationKinds.HolidaySoon, null, null, null, "holiday", holiday.Id,
                    new
                    {
                        name = holiday.Name,
                        days,
                        firstDay = days[0],
                        lastDay = days[^1],
                        starts = starts.Select(d => new { day = d.Day, minute = d.StartMinute }),
                        daysLeft,
                        startTime = firstStart is { } minute
                            ? TimeOnly.MinValue.AddMinutes(minute).ToString("HH:mm", CultureInfo.InvariantCulture)
                            : null,
                    }),
                $"holiday-soon-{holiday.Id}-{days[0]:yyyy-MM-dd}-{daysLeft}",
                staff,
                cancellationToken);
        }
    }
}
