using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Research.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.Research.Implementation;

public sealed class ResearchRepository(IdIndetailsDbContext db) : IResearchRepository
{
    public void AddCost(ResearchCost cost) => db.ResearchCosts.Add(cost);

    public async Task<decimal> SpentSinceAsync(ResearchService service, DateTime since, CancellationToken cancellationToken = default)
        => await db.ResearchCosts
            .Where(c => c.Service == service && c.OccurredAt >= since)
            .SumAsync(c => (decimal?)c.CostUsd, cancellationToken) ?? 0m;

    public async Task<decimal> SpentOnSearchAsync(ResearchService service, long searchId, CancellationToken cancellationToken = default)
        => await db.ResearchCosts
            .Where(c => c.Service == service && c.SearchId == searchId)
            .SumAsync(c => (decimal?)c.CostUsd, cancellationToken) ?? 0m;

    public async Task<IReadOnlyDictionary<ResearchProvider, decimal>> SpentOnSearchByProviderAsync(
        ResearchService service, long searchId, CancellationToken cancellationToken = default)
        => await db.ResearchCosts
            .Where(c => c.Service == service && c.SearchId == searchId)
            .GroupBy(c => c.Provider)
            .Select(g => new { Provider = g.Key, Usd = g.Sum(c => c.CostUsd) })
            .ToDictionaryAsync(x => x.Provider, x => x.Usd, cancellationToken);

    public async Task<IReadOnlyList<ResearchSource>> ListSourcesAsync(CancellationToken cancellationToken = default)
        => await db.ResearchSources.AsNoTracking().OrderBy(s => s.Domain).ToListAsync(cancellationToken);
}
