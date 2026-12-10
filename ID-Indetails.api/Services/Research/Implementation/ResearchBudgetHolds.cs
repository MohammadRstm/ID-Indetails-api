using ID_Indetails.api.Enums;
using ID_Indetails.api.Services.Research.Abstraction;

namespace ID_Indetails.api.Services.Research.Implementation;

/// <summary>
/// The room held by research calls still running, so calls made at once can't together spend past a cap. In-process,
/// like Proton's budget holds: one API instance.
/// </summary>
public sealed class ResearchBudgetHolds
{
    private readonly object _lock = new();
    private readonly List<ResearchHold> _holds = [];

    /// <summary>Taken while a hold is decided, so the spend read and the hold added belong together.</summary>
    internal SemaphoreSlim Deciding { get; } = new(1, 1);

    /// <summary>What the service's calls hold: all of them, or one search's when <paramref name="searchId"/> is given.</summary>
    public decimal Held(ResearchService service, long? searchId = null)
    {
        lock (_lock)
        {
            return _holds
                .Where(h => h.Budget.Service == service && (searchId is null || h.Budget.SearchId == searchId))
                .Sum(h => h.Amount);
        }
    }

    public ResearchHold Add(ResearchBudget budget, decimal amount)
    {
        var hold = new ResearchHold(budget, amount, Remove);
        lock (_lock) _holds.Add(hold);
        return hold;
    }

    private void Remove(ResearchHold hold)
    {
        lock (_lock) _holds.Remove(hold);
    }
}
