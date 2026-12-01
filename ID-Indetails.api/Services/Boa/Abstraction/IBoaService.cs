using ID_Indetails.api.DTO.Request.Boa;
using ID_Indetails.api.DTO.Response.Boa;

namespace ID_Indetails.api.Services.Boa.Abstraction;

/// <summary>A download: its bytes, the name it is saved under and its media type.</summary>
public sealed record BoaFile(byte[] Content, string FileName, string ContentType);

/// <summary>
/// A Design project's BOA (<c>boa:manage</c>, checked by the endpoints): rows of what the client asked for, what was
/// issued, meetings and comments, by day, downloaded as PDF or Excel. A project the caller can't see reads as 404.
/// </summary>
public interface IBoaService
{
    Task<BoaResponse> ListAsync(long projectId, CancellationToken cancellationToken = default);

    Task<BoaEntryResponse> AddAsync(long projectId, SaveBoaEntryRequest request, CancellationToken cancellationToken = default);

    Task<BoaEntryResponse> UpdateAsync(long projectId, long entryId, SaveBoaEntryRequest request, CancellationToken cancellationToken = default);

    Task DeleteAsync(long projectId, long entryId, CancellationToken cancellationToken = default);

    Task<BoaFile> PdfAsync(long projectId, BoaExportQuery query, CancellationToken cancellationToken = default);

    /// <summary>The same rows as an Excel workbook (.xlsx).</summary>
    Task<BoaFile> ExcelAsync(long projectId, BoaExportQuery query, CancellationToken cancellationToken = default);
}
