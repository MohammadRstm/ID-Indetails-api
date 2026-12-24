using ID_Indetails.api.Business.WorkEntries;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Repositories.WorkEntries.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Notifications.Abstraction;
using ID_Indetails.api.Services.WorkEntries.Abstraction;

namespace ID_Indetails.api.Services.WorkEntries.Implementation;

public sealed class RefusedTime(IWorkEntryRefusalRepository refusals, INotificationSender notifications, IClock clock) : IRefusedTime
{
    public async Task CheckAsync(long userId, IReadOnlyList<WorkEntryRules.Span> changed, CancellationToken cancellationToken = default)
    {
        if (changed.Count > 0)
        {
            var blocked = await refusals.BlockedAsync(userId, changed.Min(c => c.Start), changed.Max(c => c.End), cancellationToken);
            RefusalRules.CheckRefusedTime(changed, blocked).ThrowIfDenied();
        }
    }

    public async Task CheckRestoreAsync(long workEntryId, CancellationToken cancellationToken = default)
        => RefusalRules.CheckRestore(await refusals.IsRefusedAsync(workEntryId, cancellationToken)).ThrowIfDenied();

    public async Task TellLoggedAgainAsync(
        long userId, string name, IReadOnlyList<WorkEntryRules.Span> changed, CancellationToken cancellationToken = default)
    {
        if (changed.Count == 0)
        {
            return;
        }

        var opened = (await refusals.OpenedAsync(userId, changed.Min(c => c.Start), changed.Max(c => c.End), cancellationToken))
            .Where(o => changed.Any(c => c.Start < o.EndedAt && c.End > o.StartedAt))
            .ToList();
        foreach (var day in opened.GroupBy(o => clock.ToCompanyDate(o.StartedAt)))
        {
            var minutes = day.Sum(o => changed.Sum(c => Math.Max(0, (Earlier(c.End, o.EndedAt) - Later(c.Start, o.StartedAt)).TotalMinutes)));
            await notifications.SendAsync(
                new NotificationDraft(NotificationKinds.RefusedHoursLogged, userId, DomainCodes.Design, null, null, null,
                    new { userId, name, day = day.Key, minutes = (int)minutes }),
                day.SelectMany(o => new[] { o.RefusedById, o.OpenedById }).Distinct(),
                cancellationToken);
        }
    }

    private static DateTime Earlier(DateTime a, DateTime b) => a < b ? a : b;

    private static DateTime Later(DateTime a, DateTime b) => a > b ? a : b;
}
