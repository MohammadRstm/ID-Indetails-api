using ID_Indetails.api.DTO.Request.Execution;
using ID_Indetails.api.DTO.Response.Execution;

namespace ID_Indetails.api.Services.Execution.Abstraction;

/// <summary>The kinds of work a site may have, which the Execution admins edit in Settings.</summary>
public interface IWorkTypeService
{
    /// <summary>The types that can be picked; archived ones too for whoever edits the list.</summary>
    Task<IReadOnlyList<WorkTypeResponse>> ListAsync(bool includeArchived, CancellationToken cancellationToken = default);

    Task<WorkTypeResponse> AddAsync(WorkTypeRequest request, CancellationToken cancellationToken = default);

    Task<WorkTypeResponse> RenameAsync(long id, WorkTypeRequest request, CancellationToken cancellationToken = default);

    Task<WorkTypeResponse> ArchiveAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Puts an archived type back, last in the list.</summary>
    Task<WorkTypeResponse> RestoreAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Removes a type no site ever had (<c>422 work_type_in_use</c> otherwise).</summary>
    Task DeleteAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Saves the order of the types that can be picked; returns every type, archived ones included.</summary>
    Task<IReadOnlyList<WorkTypeResponse>> OrderAsync(WorkTypeOrderRequest request, CancellationToken cancellationToken = default);
}
