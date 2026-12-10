using ID_Indetails.api.Business.Reports;
using ID_Indetails.api.DTO.Request.Company;
using ID_Indetails.api.DTO.Response.Company;

namespace ID_Indetails.api.Services.Company.Abstraction;

/// <summary>The company's cash book (company:view and financial:view; changing it also takes financial:write, checked by the endpoints).</summary>
public interface ICompanyCashService
{
    /// <summary>The year's cash book, through its last whole month; null when the year has no opening (before the first year, or none set).</summary>
    Task<CashBook?> BookAsync(int year, CancellationToken cancellationToken = default);

    Task<CompanyCashYearResponse> YearAsync(int year, CancellationToken cancellationToken = default);

    Task<CompanyCashYearResponse> SetOpeningAsync(int year, SetCashOpeningRequest request, CancellationToken cancellationToken = default);

    Task<CompanyCashYearResponse> AddAdjustmentAsync(AddCashAdjustmentRequest request, CancellationToken cancellationToken = default);

    Task RemoveAdjustmentAsync(long id, CancellationToken cancellationToken = default);
}
