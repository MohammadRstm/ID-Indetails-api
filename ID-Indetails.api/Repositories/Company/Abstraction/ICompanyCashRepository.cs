using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.Company.Abstraction;

/// <summary>An amount on a day: USD unless it says otherwise.</summary>
public sealed record CashAmount(DateOnly Day, string Currency, decimal Amount);

/// <summary>The cash book's own records, and the company's money in and out read by day.</summary>
public interface ICompanyCashRepository
{
    Task<CompanyCashOpening?> OpeningAsync(int year, CancellationToken cancellationToken = default);

    Task<CompanyCashOpening?> OpeningForUpdateAsync(int year, CancellationToken cancellationToken = default);

    void AddOpening(CompanyCashOpening opening);

    /// <summary>Adjustments from <paramref name="from"/> to <paramref name="to"/>, oldest first, with who made each.</summary>
    Task<IReadOnlyList<(CompanyCashAdjustment Adjustment, string By)>> AdjustmentsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    Task<CompanyCashAdjustment?> AdjustmentForUpdateAsync(long id, CancellationToken cancellationToken = default);

    void AddAdjustment(CompanyCashAdjustment adjustment);

    void RemoveAdjustment(CompanyCashAdjustment adjustment);

    /// <summary>Design's live client payments, in USD.</summary>
    Task<IReadOnlyList<CashAmount>> DesignPaymentsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    /// <summary>Supervision taken from Execution sites, in USD.</summary>
    Task<IReadOnlyList<CashAmount>> SupervisionAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    /// <summary>Design's live project expenses.</summary>
    Task<IReadOnlyList<CashAmount>> DesignExpensesAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    /// <summary>Salary advances given (approved, not cancelled), on the day given.</summary>
    Task<IReadOnlyList<CashAmount>> AdvancesGivenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    /// <summary>What was paid back of advances in cash, on the day it was settled.</summary>
    Task<IReadOnlyList<CashAmount>> AdvancesRepaidInCashAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    /// <summary>A person's name for the record of who set or made something.</summary>
    Task<string> NameOfAsync(long userId, CancellationToken cancellationToken = default);
}
