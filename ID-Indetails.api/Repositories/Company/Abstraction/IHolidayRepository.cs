using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.Company.Abstraction;

public interface IHolidayRepository
{
    /// <summary>Every holiday with its days, not tracked.</summary>
    Task<IReadOnlyList<CompanyHoliday>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>With its days, tracked.</summary>
    Task<CompanyHoliday?> GetForUpdateAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>The days among <paramref name="days"/> that a holiday other than <paramref name="exceptId"/> covers.</summary>
    Task<IReadOnlyList<DateOnly>> TakenAsync(IReadOnlyCollection<DateOnly> days, long? exceptId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Design employees' entries (not deleted) touching the UTC range, tracked: the hours a holiday's days may turn
    /// into overtime, or back.
    /// </summary>
    Task<IReadOnlyList<WorkEntry>> DesignEntriesAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);

    void Add(CompanyHoliday holiday);

    void Remove(CompanyHoliday holiday);
}
