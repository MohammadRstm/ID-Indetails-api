using ID_Indetails.api.Services.Documents.Abstraction;

namespace ID_Indetails.api.Services.Reports.Abstraction;

/// <summary>
/// The monthly company report (company:view and financial:view, the super admins' by default): the company overview
/// and both businesses' money for one month, as a PDF to print or keep.
/// </summary>
public interface IMonthlyReportService
{
    /// <summary>The report of the month <paramref name="month"/> starts on; this month's runs to today.</summary>
    Task<PdfFile> PdfAsync(DateOnly month, CancellationToken cancellationToken = default);
}
