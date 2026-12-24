using ID_Indetails.api.Constants;

namespace ID_Indetails.api.Services.Notifications.Abstraction;

public static class NotificationSenderExtensions
{
    /// <summary>Every active staff member: each domain's people and the super admins. Clients aren't users, so never them.</summary>
    public static async Task<IReadOnlyList<long>> StaffAsync(this INotificationSender sender, CancellationToken cancellationToken = default)
    {
        var staff = new List<long>(await sender.SuperAdminsAsync(cancellationToken));
        foreach (var domain in DomainCodes.All)
        {
            staff.AddRange(await sender.DomainMembersAsync(domain, cancellationToken));
        }

        return staff;
    }
}
