using ID_Indetails.api.Business.Research;
using ID_Indetails.api.Repositories.Research.Abstraction;
using ID_Indetails.api.Services.Research.Abstraction;

namespace ID_Indetails.api.Services.Research.Implementation;

public sealed class ResearchSourceRegistry(IResearchRepository research) : IResearchSourceRegistry
{
    public async Task<IReadOnlyList<ResearchSourceRules.Rule>> RulesAsync(CancellationToken cancellationToken = default)
        => (await research.ListSourcesAsync(cancellationToken))
            .Select(s => new ResearchSourceRules.Rule(s.Domain, s.MayRead, s.MayQuote))
            .ToList();
}
