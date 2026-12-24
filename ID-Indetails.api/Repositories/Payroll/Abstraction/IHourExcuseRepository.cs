using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.Payroll.Abstraction;

public interface IHourExcuseRepository
{
    /// <summary>Tracked, with its days.</summary>
    Task<HourExcuse?> GetForUpdateAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Whether an excuse of the person's month gave way to hours they logged themselves (see ExcuseTrimmer).</summary>
    Task<bool> GaveWayAsync(long userId, DateOnly month, CancellationToken cancellationToken = default);

    void Add(HourExcuse excuse);
}
