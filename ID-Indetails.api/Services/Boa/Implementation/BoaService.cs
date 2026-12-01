using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Boa;
using ID_Indetails.api.Business.Projects;
using ID_Indetails.api.DTO.Request.Boa;
using ID_Indetails.api.DTO.Response.Boa;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Boa.Abstraction;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Projects.Abstraction;
using ID_Indetails.api.Services.Auth.Abstraction;
using ID_Indetails.api.Services.Boa.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Documents.Abstraction;

namespace ID_Indetails.api.Services.Boa.Implementation;

/// <summary>
/// The BOA of Design projects the caller sees. It is the keeper's own record: the rows are only what they type, dated
/// as they choose, and saving a row replaces all of it.
/// </summary>
public sealed class BoaService(
    ICurrentUser currentUser,
    IPermissionService permissions,
    IProjectRepository projects,
    IBoaRepository rows,
    IDocumentService documents,
    IUnitOfWork unitOfWork,
    IClock clock) : IBoaService
{
    private const string NotFound = "BOA row not found.";

    public async Task<BoaResponse> ListAsync(long projectId, CancellationToken cancellationToken = default)
    {
        await ProjectAsync(projectId, cancellationToken);
        var entries = (await rows.ListAsync(projectId, cancellationToken)).Select(Describe).ToList();
        return new BoaResponse(
            entries,
            entries.Count(e => e.Receipts is not null),
            entries.Count(e => e.Submissions is not null),
            entries.Count(e => e.Minutes is not null),
            entries.Count(e => e.OutsideScope));
    }

    public async Task<BoaEntryResponse> AddAsync(long projectId, SaveBoaEntryRequest request, CancellationToken cancellationToken = default)
    {
        await ProjectAsync(projectId, cancellationToken);
        var entry = new BoaEntry { ProjectId = projectId, CreatedAt = clock.UtcNow, CreatedById = currentUser.Id };
        Fill(entry, request);
        rows.Add(entry);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await DescribeAsync(projectId, entry.Id, cancellationToken);
    }

    public async Task<BoaEntryResponse> UpdateAsync(long projectId, long entryId, SaveBoaEntryRequest request, CancellationToken cancellationToken = default)
    {
        await ProjectAsync(projectId, cancellationToken);
        var entry = await rows.GetAsync(projectId, entryId, cancellationToken) ?? throw new NotFoundException(NotFound);
        Fill(entry, request);
        entry.UpdatedAt = clock.UtcNow;
        entry.UpdatedById = currentUser.Id;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await DescribeAsync(projectId, entry.Id, cancellationToken);
    }

    public async Task DeleteAsync(long projectId, long entryId, CancellationToken cancellationToken = default)
    {
        await ProjectAsync(projectId, cancellationToken);
        var entry = await rows.GetAsync(projectId, entryId, cancellationToken) ?? throw new NotFoundException(NotFound);
        rows.Remove(entry);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<BoaFile> PdfAsync(long projectId, BoaExportQuery query, CancellationToken cancellationToken = default)
    {
        var document = await DocumentAsync(projectId, query, cancellationToken);
        var pdf = BoaPdf.Render(document, await documents.LetterheadAsync(cancellationToken));
        return new BoaFile(pdf, $"{document.FileStem}.pdf", "application/pdf");
    }

    public async Task<BoaFile> ExcelAsync(long projectId, BoaExportQuery query, CancellationToken cancellationToken = default)
    {
        var document = await DocumentAsync(projectId, query, cancellationToken);
        var company = (await documents.LetterheadAsync(cancellationToken)).CompanyName;
        return new BoaFile(BoaExcel.Render(document, company), $"{document.FileStem}.xlsx",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
    }

    /// <summary>A Design project the caller sees; otherwise not found (another business) or refused (an Execution site).</summary>
    private async Task<Project> ProjectAsync(long projectId, CancellationToken cancellationToken)
    {
        var access = await permissions.GetAccessAsync(currentUser.Id, cancellationToken);
        var project = await projects.GetAsync(projectId, cancellationToken);
        if (project is null || !access.CanSee(project.DomainCode))
        {
            throw new NotFoundException("Project not found.");
        }

        BoaRules.CheckDesign(project.DomainCode).ThrowIfDenied();
        return project;
    }

    private async Task<BoaDocument> DocumentAsync(long projectId, BoaExportQuery query, CancellationToken cancellationToken)
    {
        var project = await ProjectAsync(projectId, cancellationToken);
        var entries = (await rows.ListAsync(projectId, cancellationToken))
            .Where(e => BoaRules.InPeriod(e.Date, query.From, query.To))
            .Select(Describe)
            .ToList();
        var code = ProjectCodeRules.Full(project.ProjectCode, project.BuildingCode);
        var today = clock.CompanyToday;
        return new BoaDocument(
            project.Title, code, project.Location, project.Client?.Name,
            query.From ?? entries.FirstOrDefault()?.Date, query.To ?? entries.LastOrDefault()?.Date,
            today, entries, $"boa-{code}-{today:yyyy-MM-dd}");
    }

    private async Task<BoaEntryResponse> DescribeAsync(long projectId, long entryId, CancellationToken cancellationToken)
        => Describe((await rows.ListAsync(projectId, cancellationToken)).Single(e => e.Id == entryId));

    private static void Fill(BoaEntry entry, SaveBoaEntryRequest request)
    {
        entry.Date = request.Date;
        entry.Receipts = BoaRules.Clean(request.Receipts);
        entry.Submissions = BoaRules.Clean(request.Submissions);
        entry.Minutes = BoaRules.Clean(request.Minutes);
        entry.ClientComments = BoaRules.Clean(request.ClientComments);
        entry.OutsideScope = request.OutsideScope;
    }

    private static BoaEntryResponse Describe(BoaEntry e)
    {
        var by = e.UpdatedBy ?? e.CreatedBy;
        string? name = null;
        if (by is not null)
        {
            var full = $"{by.FirstName} {by.LastName}".Trim();
            name = full.Length > 0 ? full : by.Email;
        }

        return new BoaEntryResponse(e.Id, e.Date, e.Receipts, e.Submissions, e.Minutes, e.ClientComments, e.OutsideScope, e.CreatedAt, e.UpdatedAt, name);
    }
}

/// <summary>What a download shows: the project, the days it covers, and its rows.</summary>
public sealed record BoaDocument(
    string ProjectTitle,
    string ProjectCode,
    string? Location,
    string? Client,
    DateOnly? From,
    DateOnly? To,
    DateOnly Issued,
    IReadOnlyList<BoaEntryResponse> Entries,
    string FileStem);
