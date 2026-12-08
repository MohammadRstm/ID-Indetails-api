using ID_Indetails.api.Services.Documents.Abstraction;

namespace ID_Indetails.api.Services.Reports.Abstraction;

/// <summary>
/// The annual company report (company:view and financial:view, the super admins' by default): a calendar year of the
/// company overview and both businesses' money, as a PDF to print or keep. The year in progress runs to today.
/// </summary>
public interface IAnnualReportService
{
    Task<PdfFile> PdfAsync(int year, CancellationToken cancellationToken = default);
}
