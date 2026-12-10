using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.Company.Abstraction;

public interface IProjectTypeRepository
{
    /// <summary>First to last; archived ones only when asked for. Tracked, so the caller may change them.</summary>
    Task<IReadOnlyList<ProjectType>> ListAsync(bool includeArchived, CancellationToken cancellationToken = default);

    /// <summary>Untracked.</summary>
    Task<ProjectType?> GetAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Tracked.</summary>
    Task<ProjectType?> GetForUpdateAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Whether another type, archived or not, has this name in any case.</summary>
    Task<bool> NameTakenAsync(string name, long? exceptId, CancellationToken cancellationToken = default);

    /// <summary>The types that projects carry.</summary>
    Task<IReadOnlySet<long>> UsedIdsAsync(CancellationToken cancellationToken = default);

    /// <summary>Whether a project carries the type.</summary>
    Task<bool> InUseAsync(long id, CancellationToken cancellationToken = default);

    void Add(ProjectType type);

    void Remove(ProjectType type);
}
