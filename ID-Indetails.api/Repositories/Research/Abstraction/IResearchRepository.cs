using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.Research.Abstraction;

public interface IResearchRepository
{
    void AddCost(ResearchCost cost);

    /// <summary>What the service spent since <paramref name="since"/>.</summary>
    Task<decimal> SpentSinceAsync(ResearchService service, DateTime since, CancellationToken cancellationToken = default);

    /// <summary>What one search of the service spent.</summary>
    Task<decimal> SpentOnSearchAsync(ResearchService service, long searchId, CancellationToken cancellationToken = default);

    /// <summary>What one search of the service spent with each provider.</summary>
    Task<IReadOnlyDictionary<ResearchProvider, decimal>> SpentOnSearchByProviderAsync(
        ResearchService service, long searchId, CancellationToken cancellationToken = default);

    /// <summary>Every site in the source registry, untracked.</summary>
    Task<IReadOnlyList<ResearchSource>> ListSourcesAsync(CancellationToken cancellationToken = default);
}
