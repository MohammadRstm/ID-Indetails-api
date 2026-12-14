using ID_Indetails.api.Business.Finance;

namespace ID_Indetails.api.Repositories.Finance.Abstraction;

/// <summary>Everything a project's money is calculated from, loaded for many projects at once (one query per source).</summary>
public interface IProjectFinanceRepository
{
    Task<IReadOnlyList<ExchangeRateTable.Rate>> ExchangeRatesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WorkEntryRow>> WorkEntriesAsync(IReadOnlyCollection<long> projectIds, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ProjectFinance.PayRecord>> PayHistoryAsync(IReadOnlyCollection<long> userIds, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExpenseRow>> ExpensesAsync(IReadOnlyCollection<long> projectIds, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SiteExpenseRow>> SiteExpensesAsync(IReadOnlyCollection<long> projectIds, CancellationToken cancellationToken = default);

    /// <summary>The days of ground labour reported day by day.</summary>
    Task<IReadOnlyList<GroundLabourRow>> GroundLabourAsync(IReadOnlyCollection<long> projectIds, CancellationToken cancellationToken = default);

    /// <summary>The weeks of ground labour reported as one sum.</summary>
    Task<IReadOnlyList<LabourLumpSumRow>> LabourLumpSumsAsync(IReadOnlyCollection<long> projectIds, CancellationToken cancellationToken = default);

    /// <summary>Live payments of one project: the day each was received and its USD value net of TVA.</summary>
    Task<IReadOnlyList<(DateOnly ReceivedOn, decimal AmountUsd)>> PaymentsAsync(long projectId, CancellationToken cancellationToken = default);

    /// <summary>Live payments per project, in USD: what the client paid, and the TVA inside it.</summary>
    Task<IReadOnlyDictionary<long, (decimal Received, decimal Tva)>> ReceivedAsync(IReadOnlyCollection<long> projectIds, CancellationToken cancellationToken = default);

    /// <summary>Per project, in USD: what was moved into the pocket money, and what the pocket paid out to it.</summary>
    Task<IReadOnlyDictionary<long, (decimal ToPocket, decimal FromPocket)>> PocketAsync(IReadOnlyCollection<long> projectIds, CancellationToken cancellationToken = default);

    /// <summary>Each Design project's applied variation orders that carry no TVA, their totals added up.</summary>
    Task<IReadOnlyDictionary<long, decimal>> UntaxedVosAsync(IReadOnlyCollection<long> projectIds, CancellationToken cancellationToken = default);

    /// <summary>One project's pocket movements, as it sees them: when (UTC) and the USD it gained (a payout) or lost (a contribution).</summary>
    Task<IReadOnlyList<(DateTime At, decimal AmountUsd)>> PocketMovesAsync(long projectId, CancellationToken cancellationToken = default);
}

/// <param name="TeamId">The logger's department when the hours were logged.</param>
/// <param name="OutsideScope">Work the client asked for beyond what was agreed.</param>
public sealed record WorkEntryRow(long Id, long ProjectId, long UserId, DateTime StartedAt, int Minutes, long? TeamId = null, bool OutsideScope = false);

public sealed record ExpenseRow(long ProjectId, string Currency, decimal Amount, DateOnly SpentOn);

public sealed record SiteExpenseRow(long ProjectId, string Currency, decimal Total, DateOnly SpentOn);

public sealed record GroundLabourRow(long ProjectId, DateOnly WorkDate, decimal Cost);

public sealed record LabourLumpSumRow(long ProjectId, DateOnly WeekStart, decimal LumpSum);
