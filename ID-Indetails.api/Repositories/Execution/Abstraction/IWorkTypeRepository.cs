using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.Execution.Abstraction;

public interface IWorkTypeRepository
{
    /// <summary>First to last; archived ones only when asked for. Tracked, so the caller may change them.</summary>
    Task<IReadOnlyList<WorkType>> ListAsync(bool includeArchived, CancellationToken cancellationToken = default);

    /// <summary>Tracked.</summary>
    Task<WorkType?> GetForUpdateAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Whether another type, archived or not, has this name in any case.</summary>
    Task<bool> NameTakenAsync(string name, long? exceptId, CancellationToken cancellationToken = default);

    /// <summary>The types sites have, or had.</summary>
    Task<IReadOnlySet<long>> UsedIdsAsync(CancellationToken cancellationToken = default);

    /// <summary>Whether a site has the type, or had it.</summary>
    Task<bool> InUseAsync(long id, CancellationToken cancellationToken = default);

    void Add(WorkType type);

    void Remove(WorkType type);
}
