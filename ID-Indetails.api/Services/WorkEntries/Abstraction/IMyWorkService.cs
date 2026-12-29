using ID_Indetails.api.DTO.Request.WorkEntries;
using ID_Indetails.api.DTO.Response.WorkEntries;

namespace ID_Indetails.api.Services.WorkEntries.Abstraction;

/// <summary>A person's own view of their work, and the same summary for people who see everyone's work.</summary>
public interface IMyWorkService
{
    Task<WorkSummaryResponse> SummaryForMeAsync(WorkSummaryQuery query, CancellationToken cancellationToken = default);

    Task<WorkSummaryResponse> SummaryForPersonAsync(long userId, WorkSummaryQuery query, CancellationToken cancellationToken = default);

    /// <summary>The open projects of one business, Design unless Execution is asked for.</summary>
    Task<IReadOnlyList<MyProjectResponse>> MyProjectsAsync(MyProjectsQuery query, CancellationToken cancellationToken = default);

    Task<MyProjectWorkResponse> MyProjectWorkAsync(long projectId, CancellationToken cancellationToken = default);

    /// <summary>The caller's entries and the domain's meetings on a day (today when not given).</summary>
    Task<MyDayResponse> MyDayAsync(DateOnly? date, CancellationToken cancellationToken = default);
}
