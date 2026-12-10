using ID_Indetails.api.Constants;
using ID_Indetails.api.Models;
using ID_Indetails.api.Services.Notifications.Abstraction;

namespace ID_Indetails.api.Services.Talent.Implementation;

/// <summary>Who hears that applications came in (docs/talent.md, "Notifications"). Staged: the caller saves.</summary>
public sealed class TalentNotifier(INotificationSender sender)
{
    /// <summary>
    /// One rolling notification per job (or the general pool), counting what came in since it was last read: to the
    /// job's owner, or to whoever holds <c>talent:manage</c> when it has none.
    /// </summary>
    public async Task ApplicationArrivedAsync(JobPosition? job, CancellationToken cancellationToken)
    {
        var recipients = job?.OwnerId is { } owner
            ? [owner]
            : await sender.HoldersAsync(DomainCodes.Talent, PermissionCodes.TalentManage, cancellationToken);
        await sender.SendDigestAsync(
            new NotificationDraft(
                NotificationKinds.TalentApplications, null, DomainCodes.Talent, null, job is null ? null : "job_position", job?.Id, new { job = job?.Title }),
            $"talent_applications:{job?.Id ?? 0}",
            recipients,
            restartOnceRead: true,
            cancellationToken);
    }
}
