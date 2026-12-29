using ID_Indetails.api.DTO.Request.Files;
using ID_Indetails.api.DTO.Request.Projects;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.Finance;
using ID_Indetails.api.DTO.Response.Projects;

namespace ID_Indetails.api.Services.Projects.Abstraction;

public interface IProjectService
{
    Task<PagedResponse<ProjectSummaryResponse>> ListAsync(ProjectListQuery query, CancellationToken cancellationToken = default);

    /// <summary>The money of every project <paramref name="query"/> matches, whatever the page.</summary>
    Task<ProjectListTotalsResponse> TotalsAsync(ProjectListQuery query, CancellationToken cancellationToken = default);

    /// <summary>Money is included only for callers with <c>financial:view</c>.</summary>
    Task<ProjectResponse> GetAsync(long projectId, CancellationToken cancellationToken = default);

    Task<ProjectResponse> CreateAsync(CreateProjectRequest request, CancellationToken cancellationToken = default);

    Task<ProjectResponse> UpdateAsync(long projectId, UpdateProjectRequest request, CancellationToken cancellationToken = default);

    /// <summary>The project code a new project of the domain would get, and which project has a typed one, if any.</summary>
    Task<NextProjectCodeResponse> NextCodeAsync(NextProjectCodeQuery query, CancellationToken cancellationToken = default);

    /// <summary>The palette's colours, each with the business's open project that has it, for the colour picker.</summary>
    Task<IReadOnlyList<ProjectColorResponse>> ColorsAsync(ProjectColorsQuery query, CancellationToken cancellationToken = default);

    /// <summary>Trades colours with another project of the same business, in one go; returns this project.</summary>
    Task<ProjectResponse> SwapColorAsync(long projectId, SwapProjectColorRequest request, CancellationToken cancellationToken = default);

    /// <summary>Design only, while revenue isn't locked: client work or internal, and the client.</summary>
    Task<ProjectResponse> UpdateBillingAsync(long projectId, UpdateProjectBillingRequest request, CancellationToken cancellationToken = default);

    /// <summary>Design client projects only, while revenue isn't locked: the customer payment and why it changes.</summary>
    Task<ProjectResponse> UpdatePaymentAsync(long projectId, UpdateProjectPaymentRequest request, CancellationToken cancellationToken = default);

    /// <summary>Execution only: who oversees the site, all of them (active employees who work in Execution; none is fine).</summary>
    Task<ProjectResponse> UpdateStaffAsync(long projectId, UpdateProjectStaffRequest request, CancellationToken cancellationToken = default);

    /// <summary>The project's own photo, shown instead of its icon tile, from the caller's upload (an image).</summary>
    Task<ProjectResponse> SetPhotoAsync(long projectId, AttachFileRequest request, CancellationToken cancellationToken = default);

    /// <summary>Back to the icon tile.</summary>
    Task<ProjectResponse> RemovePhotoAsync(long projectId, CancellationToken cancellationToken = default);

    /// <summary>The project's payment changes, newest first; needs financial:view.</summary>
    Task<IReadOnlyList<ProjectPaymentChangeResponse>> PaymentChangesAsync(long projectId, CancellationToken cancellationToken = default);

    /// <summary>Execution only, while revenue isn't locked.</summary>
    Task<ProjectResponse> UpdatePricingAsync(long projectId, UpdateProjectPricingRequest request, CancellationToken cancellationToken = default);
}
