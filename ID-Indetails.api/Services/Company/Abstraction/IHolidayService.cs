using ID_Indetails.api.DTO.Request.Company;
using ID_Indetails.api.DTO.Response.Company;

namespace ID_Indetails.api.Services.Company.Abstraction;

/// <summary>The company holidays, each day with its holiday's name. Every hours and pay calculation reads them.</summary>
public interface IHolidayCalendar
{
    /// <summary>Every holiday day with its holiday's name; cached, and dropped whenever a holiday changes.</summary>
    Task<IReadOnlyDictionary<DateOnly, string>> DaysAsync(CancellationToken cancellationToken = default);

    /// <summary>The holiday days that start at an hour, with that minute after midnight; cached with the days.</summary>
    Task<IReadOnlyDictionary<DateOnly, int>> StartsAsync(CancellationToken cancellationToken = default);

    void Forget();
}

public interface IHolidayService
{
    /// <summary>The holidays with a day in <paramref name="year"/> (this year when null), first day first.</summary>
    Task<IReadOnlyList<HolidayResponse>> ListAsync(int? year, CancellationToken cancellationToken = default);

    /// <summary>How many people already logged hours on these days, which a holiday would turn into overtime.</summary>
    Task<HolidayHoursResponse> HoursAsync(IReadOnlyList<DateOnly> days, CancellationToken cancellationToken = default);

    Task<HolidayResponse> AddAsync(SaveHolidayRequest request, CancellationToken cancellationToken = default);

    Task<HolidayResponse> UpdateAsync(long id, SaveHolidayRequest request, CancellationToken cancellationToken = default);

    Task DeleteAsync(long id, CancellationToken cancellationToken = default);
}
