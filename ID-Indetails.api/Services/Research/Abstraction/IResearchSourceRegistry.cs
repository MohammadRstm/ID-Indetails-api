using ID_Indetails.api.Business.Research;

namespace ID_Indetails.api.Services.Research.Abstraction;

/// <summary>The source registry's rules (docs/research.md, "Sources"), read once per search.</summary>
public interface IResearchSourceRegistry
{
    Task<IReadOnlyList<ResearchSourceRules.Rule>> RulesAsync(CancellationToken cancellationToken = default);
}
