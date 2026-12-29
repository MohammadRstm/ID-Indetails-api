using System.Text.Json;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Notifications.Abstraction;
using ID_Indetails.api.Repositories.WorkEntries.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Notifications.Abstraction;
using ID_Indetails.api.Services.Push.Abstraction;
using ID_Indetails.api.Services.Realtime.Abstraction;
using ID_Indetails.api.Services.WorkEntries.Abstraction;

namespace ID_Indetails.api.Services.WorkEntries.Implementation;

/// <summary>
/// Recipients are the active people who see everyone's work there (<c>work_entry:view_all</c>), never the author; work
/// on an Execution site goes only to those of them who also see sites' hours (<c>site_hours:view</c>). <c>all</c> sends
/// one notification per entry, <c>long</c> only for entries of 3 hours or more, <c>digest</c> keeps one notification per
/// recipient per day that sums the day's work, and <c>off</c> sends nothing.
/// </summary>
public sealed class WorkLogNotifier(
    INotificationSender sender,
    IWorkEntryRepository entries,
    INotificationRepository notifications,
    ILiveUpdates live,
    IPushQueue pushes,
    IClock clock) : IWorkLogNotifier
{
    public const int LongEntryMinutes = 180;

    private sealed record DigestPayload(int Minutes, string LatestName, string ProjectTitle);

    public async Task NotifyAsync(
        WorkEntry entry,
        Project project,
        string authorName,
        EntryNotificationMode mode,
        CancellationToken cancellationToken = default)
    {
        var minutes = (int)(entry.EndedAt - entry.StartedAt).TotalMinutes;
        if (mode == EntryNotificationMode.Off || (mode == EntryNotificationMode.Long && minutes < LongEntryMinutes))
        {
            return;
        }

        var projectTitle = project.Title;
        var recipients = await RecipientsAsync(entry.UserId, project.DomainCode, cancellationToken);
        if (recipients.Count == 0)
        {
            return;
        }

        if (mode != EntryNotificationMode.Digest)
        {
            await sender.SendAsync(
                new NotificationDraft(
                    NotificationKinds.WorkLogged,
                    entry.UserId,
                    project.DomainCode,
                    entry.ProjectId,
                    "work_entry",
                    entry.Id,
                    new { authorName, projectTitle, minutes, description = entry.Description }),
                recipients,
                cancellationToken);
            return;
        }

        await entries.LockDomainAsync(DomainCodes.Design, cancellationToken);
        live.NotificationsChanged(recipients);
        var digestKey = $"work-digest-{clock.CompanyToday:yyyy-MM-dd}";
        var changed = new List<Notification>();
        foreach (var recipientId in recipients)
        {
            var digest = await notifications.GetDigestForUpdateAsync(recipientId, digestKey, cancellationToken);
            if (digest is null)
            {
                var created = new Notification
                {
                    RecipientId = recipientId,
                    Kind = NotificationKinds.WorkDigest,
                    ActorId = entry.UserId,
                    ProjectId = entry.ProjectId,
                    DigestKey = digestKey,
                    Count = 1,
                    Payload = JsonSerializer.Serialize(new DigestPayload(minutes, authorName, projectTitle), JsonSerializerOptions.Web),
                    CreatedAt = clock.UtcNow,
                };
                notifications.Add(created);
                changed.Add(created);
                continue;
            }

            var sofar = digest.Payload is null ? null : JsonSerializer.Deserialize<DigestPayload>(digest.Payload, JsonSerializerOptions.Web);
            digest.Count++;
            digest.ActorId = entry.UserId;
            digest.ProjectId = entry.ProjectId;
            digest.Payload = JsonSerializer.Serialize(new DigestPayload((sofar?.Minutes ?? 0) + minutes, authorName, projectTitle), JsonSerializerOptions.Web);
            digest.CreatedAt = clock.UtcNow;
            digest.ReadAt = null;
            changed.Add(digest);
        }

        pushes.Notifications(changed, digest: true);
    }

    private async Task<IReadOnlyList<long>> RecipientsAsync(long authorId, string business, CancellationToken cancellationToken)
    {
        var reviewers = (await sender.HoldersAsync(DomainCodes.Design, PermissionCodes.WorkEntryViewAll, cancellationToken))
            .Where(id => id != authorId)
            .ToList();
        return business == DomainCodes.Execution
            ? reviewers.Intersect(await sender.HoldersAsync(DomainCodes.Execution, PermissionCodes.SiteHoursView, cancellationToken)).ToList()
            : reviewers;
    }
}
