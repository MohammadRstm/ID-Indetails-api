using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.Boa.Abstraction;

public interface IBoaRepository
{
    /// <summary>A project's rows by day, oldest first, with who last saved each.</summary>
    Task<IReadOnlyList<BoaEntry>> ListAsync(long projectId, CancellationToken cancellationToken = default);

    Task<BoaEntry?> GetAsync(long projectId, long entryId, CancellationToken cancellationToken = default);

    void Add(BoaEntry entry);

    void Remove(BoaEntry entry);
}
