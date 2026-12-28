using ID_Indetails.api.DTO.Request.WorkEntries;
using ID_Indetails.api.DTO.Response.WorkEntries;

namespace ID_Indetails.api.Services.WorkEntries.Abstraction;

/// <summary>Refusing the hours people logged (see <c>Business/WorkEntries/RefusalRules</c>).</summary>
public interface IWorkEntryRefusalService
{
    /// <summary>Refused hours that stand. Without <c>work_entry:view_all</c>, only the caller's own.</summary>
    Task<IReadOnlyList<RefusedHoursResponse>> ListAsync(RefusalListQuery query, CancellationToken cancellationToken = default);

    /// <summary>What refusing would do to the person's day, month and pay. Changes nothing.</summary>
    Task<RefusalPreviewResponse> PreviewAsync(RefusalPreviewRequest request, CancellationToken cancellationToken = default);

    /// <summary>Refuses the hours and tells the person; returns the day's refused hours.</summary>
    Task<IReadOnlyList<RefusedHoursResponse>> RefuseAsync(RefuseHoursRequest request, CancellationToken cancellationToken = default);

    /// <summary>Lets the person log all their refused time of a day again; returns the day's refused hours.</summary>
    Task<IReadOnlyList<RefusedHoursResponse>> OpenAsync(OpenRefusedDayRequest request, CancellationToken cancellationToken = default);

    /// <summary>Undoes a refusal: the time counts again.</summary>
    Task UndoAsync(long id, CancellationToken cancellationToken = default);
}
