using ID_Indetails.api.DTO.Request.Company;
using ID_Indetails.api.DTO.Response.Company;

namespace ID_Indetails.api.Services.Company.Abstraction;

public interface IProjectTypeService
{
    /// <summary>The types that can be picked; archived ones too for someone who manages company settings.</summary>
    Task<IReadOnlyList<ProjectTypeResponse>> ListAsync(bool includeArchived, CancellationToken cancellationToken = default);

    Task<ProjectTypeResponse> AddAsync(ProjectTypeRequest request, CancellationToken cancellationToken = default);

    Task<ProjectTypeResponse> RenameAsync(long id, ProjectTypeRequest request, CancellationToken cancellationToken = default);

    Task<ProjectTypeResponse> ArchiveAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Puts an archived type back, last in the list.</summary>
    Task<ProjectTypeResponse> RestoreAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Removes a type no project carries (<c>422 project_type_in_use</c> otherwise).</summary>
    Task DeleteAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Saves the order of the types that can be picked; returns every type, archived ones included.</summary>
    Task<IReadOnlyList<ProjectTypeResponse>> OrderAsync(ProjectTypeOrderRequest request, CancellationToken cancellationToken = default);
}
