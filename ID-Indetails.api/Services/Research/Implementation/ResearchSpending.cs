using ID_Indetails.api.Business.Research;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Research.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Research.Abstraction;

namespace ID_Indetails.api.Services.Research.Implementation;

/// <summary>
/// The ledger and caps behind every research call (<see cref="IResearchSpending"/>). A singleton: each read and write
/// runs in a scope of its own, so a cost is saved the moment its call returns, whatever the caller does next.
/// </summary>
public sealed class ResearchSpending(IServiceScopeFactory scopes, ResearchBudgetHolds holds, IClock clock) : IResearchSpending
{
    public async Task<ResearchHold> HoldAsync(ResearchBudget budget, decimal estimateUsd, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(estimateUsd);
        await holds.Deciding.WaitAsync(cancellationToken);
        try
        {
            using var scope = scopes.CreateScope();
            var research = scope.ServiceProvider.GetRequiredService<IResearchRepository>();
            foreach (var cap in budget.Caps)
            {
                var (spent, held) = cap.Scope switch
                {
                    ResearchCapScope.Month => (
                        await research.SpentSinceAsync(budget.Service, ResearchBudgetRules.MonthStart(clock.UtcNow), cancellationToken),
                        holds.Held(budget.Service)),
                    _ => (
                        await research.SpentOnSearchAsync(budget.Service, SearchIdOf(budget), cancellationToken),
                        holds.Held(budget.Service, SearchIdOf(budget))),
                };
                if (!ResearchBudgetRules.Fits(spent, held, estimateUsd, cap.LimitUsd))
                {
                    throw new ResearchCapReachedException(cap.Scope, cap.LimitUsd);
                }
            }

            return holds.Add(budget, estimateUsd);
        }
        finally
        {
            holds.Deciding.Release();
        }
    }

    public async Task RecordAsync(ResearchHold hold, ResearchCostEntry cost, CancellationToken cancellationToken = default)
    {
        try
        {
            using var scope = scopes.CreateScope();
            scope.ServiceProvider.GetRequiredService<IResearchRepository>().AddCost(new ResearchCost
            {
                Service = hold.Budget.Service,
                Provider = cost.Provider,
                Purpose = cost.Purpose,
                Model = cost.Model,
                InputTokens = cost.InputTokens,
                OutputTokens = cost.OutputTokens,
                CacheReadTokens = cost.CacheReadTokens,
                CacheWriteTokens = cost.CacheWriteTokens,
                WebSearches = cost.WebSearches,
                WebFetches = cost.WebFetches,
                Units = cost.Units,
                CostUsd = Math.Max(0, cost.CostUsd),
                Estimated = cost.Estimated,
                SearchId = hold.Budget.SearchId,
                OccurredAt = clock.UtcNow,
            });

            // a call that was paid for is recorded even while its search is being cancelled
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(CancellationToken.None);
        }
        finally
        {
            hold.Dispose();
        }
    }

    public async Task<decimal> SpentThisMonthAsync(ResearchService service, CancellationToken cancellationToken = default)
    {
        using var scope = scopes.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IResearchRepository>()
            .SpentSinceAsync(service, ResearchBudgetRules.MonthStart(clock.UtcNow), cancellationToken);
    }

    public async Task<decimal> SpentOnSearchAsync(ResearchService service, long searchId, CancellationToken cancellationToken = default)
    {
        using var scope = scopes.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IResearchRepository>().SpentOnSearchAsync(service, searchId, cancellationToken);
    }

    private static long SearchIdOf(ResearchBudget budget)
        => budget.SearchId ?? throw new ArgumentException("A search cap needs the search's id.", nameof(budget));
}
