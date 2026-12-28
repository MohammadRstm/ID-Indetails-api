using ID_Indetails.api.Business.WorkEntries;

namespace ID_Indetails.api.Services.WorkEntries.Abstraction;

/// <summary>A person's refused time, as the changes they make to their own logs meet it.</summary>
public interface IRefusedTime
{
    /// <summary>Fails when the new or moved work falls on refused time that is still blocked.</summary>
    Task CheckAsync(long userId, IReadOnlyList<WorkEntryRules.Span> changed, CancellationToken cancellationToken = default);

    /// <summary>Fails when the deleted entry is refused time: only undoing the refusal brings it back.</summary>
    Task CheckRestoreAsync(long workEntryId, CancellationToken cancellationToken = default);

    /// <summary>Tells whoever refused or opened the time that it has been logged again.</summary>
    Task TellLoggedAgainAsync(long userId, string name, IReadOnlyList<WorkEntryRules.Span> changed, CancellationToken cancellationToken = default);
}
