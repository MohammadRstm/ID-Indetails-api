using ID_Indetails.api.Business.WorkEntries;
using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.WorkEntries.Abstraction;

/// <summary>A standing refusal, with the refused entry as the API shows it.</summary>
public sealed record RefusalView(
    long Id,
    WorkEntryView Entry,
    DateTime LogStartedAt,
    DateTime LogEndedAt,
    string Reason,
    long RefusedById,
    string RefusedByName,
    DateTime RefusedAt,
    bool RelogOpen);

/// <summary>Refused time opened for logging again, and who refused and opened it.</summary>
public sealed record OpenedRefusal(DateTime StartedAt, DateTime EndedAt, long RefusedById, long OpenedById);

/// <summary>Refused hours. Every read of more than one leaves out the undone ones.</summary>
public interface IWorkEntryRefusalRepository
{
    void Add(WorkEntryRefusal refusal);

    /// <summary>The hours a refusal is about, undone or not; null when there is no such refusal. Not tracked.</summary>
    Task<WorkEntry?> EntryOfAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Tracked, with its entry and the entry's project; undone or not.</summary>
    Task<WorkEntryRefusal?> GetForUpdateAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Tracked, with their entries and the entries' projects: the person's refused time starting in [from, to) that is still blocked.</summary>
    Task<IReadOnlyList<WorkEntryRefusal>> BlockedForUpdateAsync(long userId, DateTime from, DateTime to, CancellationToken cancellationToken = default);

    /// <summary>Refused time starting in [from, to), earliest first; everyone's when <paramref name="userId"/> is null. Not tracked.</summary>
    Task<IReadOnlyList<RefusalView>> ListAsync(long? userId, DateTime from, DateTime to, CancellationToken cancellationToken = default);

    /// <summary>The person's still blocked time overlapping [from, to).</summary>
    Task<IReadOnlyList<RefusalRules.Stretch>> BlockedAsync(long userId, DateTime from, DateTime to, CancellationToken cancellationToken = default);

    /// <summary>The person's refused time overlapping [from, to) that was opened for logging again.</summary>
    Task<IReadOnlyList<OpenedRefusal>> OpenedAsync(long userId, DateTime from, DateTime to, CancellationToken cancellationToken = default);

    /// <summary>Everyone with still blocked time starting in [from, to).</summary>
    Task<IReadOnlyList<long>> PeopleBlockedAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);

    Task<bool> IsRefusedAsync(long workEntryId, CancellationToken cancellationToken = default);

    /// <summary>Whether the person has live work in [from, to): any, or only what was logged or changed after <paramref name="since"/>.</summary>
    Task<bool> HasWorkAsync(long userId, DateTime from, DateTime to, DateTime? since, CancellationToken cancellationToken = default);
}
