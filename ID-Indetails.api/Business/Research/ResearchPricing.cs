using ID_Indetails.api.Business.Proton;

namespace ID_Indetails.api.Business.Research;

/// <summary>
/// What a research call cost: its tokens at the model's rate card (the same arithmetic as Proton's,
/// <see cref="ProtonUsageRules.CostOf"/>) plus each web search's fee. A web fetch costs only the tokens it adds.
/// </summary>
public static class ResearchPricing
{
    public static decimal ClaudeCost(ProtonTokens tokens, ProtonTokenPrices prices, int webSearches, decimal webSearchUsd)
        => ProtonUsageRules.CostOf(tokens, prices) + webSearches * webSearchUsd;
}
