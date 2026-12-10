using System.Text.Json;
using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Auth;
using ID_Indetails.api.Business.Company;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Company;
using ID_Indetails.api.DTO.Response.Company;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Activity.Abstraction;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Company.Abstraction;
using ID_Indetails.api.Services.Auth.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Company.Abstraction;

namespace ID_Indetails.api.Services.Company.Implementation;

/// <summary>The company's project types (see <c>Business/Company/ProjectTypeRules</c>).</summary>
public sealed class ProjectTypeService(
    ICurrentUser currentUser,
    IPermissionService permissions,
    IProjectTypeRepository types,
    IActivityEventRepository activity,
    IUnitOfWork unitOfWork,
    IClock clock) : IProjectTypeService
{
    private const string SubjectType = "project_type";

    public async Task<IReadOnlyList<ProjectTypeResponse>> ListAsync(bool includeArchived, CancellationToken cancellationToken = default)
    {
        if (includeArchived)
        {
            (await permissions.GetAccessAsync(currentUser.Id, cancellationToken)).Require(PermissionCodes.CompanySettingsManage);
        }

        return await DescribeAsync(await types.ListAsync(includeArchived, cancellationToken), cancellationToken);
    }

    public async Task<ProjectTypeResponse> AddAsync(ProjectTypeRequest request, CancellationToken cancellationToken = default)
    {
        var name = request.Name.Trim();
        await EnsureNameFreeAsync(name, null, cancellationToken);

        var type = new ProjectType
        {
            Name = name,
            Position = ProjectTypeRules.NextPosition((await types.ListAsync(true, cancellationToken)).Select(t => t.Position)),
            CreatedAt = clock.UtcNow,
        };
        types.Add(type);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        activity.Add(Event(type, "added"));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToResponse(type, inUse: false);
    }

    public async Task<ProjectTypeResponse> RenameAsync(long id, ProjectTypeRequest request, CancellationToken cancellationToken = default)
    {
        var type = await FindAsync(id, cancellationToken);
        var name = request.Name.Trim();
        await EnsureNameFreeAsync(name, id, cancellationToken);

        type.Name = name;
        activity.Add(Event(type, "renamed"));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToResponse(type, await types.InUseAsync(type.Id, cancellationToken));
    }

    public async Task<ProjectTypeResponse> ArchiveAsync(long id, CancellationToken cancellationToken = default)
    {
        var type = await FindAsync(id, cancellationToken);
        if (type.ArchivedAt is null)
        {
            type.ArchivedAt = clock.UtcNow;
            activity.Add(Event(type, "archived"));
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return ToResponse(type, await types.InUseAsync(type.Id, cancellationToken));
    }

    public async Task<ProjectTypeResponse> RestoreAsync(long id, CancellationToken cancellationToken = default)
    {
        var type = await FindAsync(id, cancellationToken);
        if (type.ArchivedAt is not null)
        {
            type.ArchivedAt = null;
            type.Position = ProjectTypeRules.NextPosition((await types.ListAsync(true, cancellationToken)).Select(t => t.Position));
            activity.Add(Event(type, "restored"));
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return ToResponse(type, await types.InUseAsync(type.Id, cancellationToken));
    }

    public async Task DeleteAsync(long id, CancellationToken cancellationToken = default)
    {
        var type = await FindAsync(id, cancellationToken);
        ProjectTypeRules.CheckDeletable(await types.InUseAsync(id, cancellationToken)).ThrowIfDenied();

        // the event keeps the name: the type itself is gone
        activity.Add(Event(type, "deleted"));
        types.Remove(type);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ProjectTypeResponse>> OrderAsync(ProjectTypeOrderRequest request, CancellationToken cancellationToken = default)
    {
        var all = await types.ListAsync(true, cancellationToken);
        var active = all.Where(t => t.ArchivedAt is null).ToList();
        ProjectTypeRules.CheckOrder(active.Select(t => t.Id), request.Ids).ThrowIfDenied();

        var byId = active.ToDictionary(t => t.Id);
        for (var index = 0; index < request.Ids.Count; index++)
        {
            byId[request.Ids[index]].Position = index + 1;
        }

        activity.Add(new ActivityEvent
        {
            Kind = ActivityEventKinds.ProjectTypeChanged,
            OccurredAt = clock.UtcNow,
            ActorId = currentUser.Id,
            SubjectType = SubjectType,
            Payload = JsonSerializer.Serialize(new { change = "reordered" }),
        });
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await DescribeAsync(await types.ListAsync(true, cancellationToken), cancellationToken);
    }

    private async Task<ProjectType> FindAsync(long id, CancellationToken cancellationToken)
        => await types.GetForUpdateAsync(id, cancellationToken) ?? throw new NotFoundException("Project type not found.");

    private async Task EnsureNameFreeAsync(string name, long? exceptId, CancellationToken cancellationToken)
    {
        if (await types.NameTakenAsync(name, exceptId, cancellationToken))
        {
            throw new ConflictException(ErrorCodes.ProjectTypeTaken, "There is already a project type with this name.");
        }
    }

    private ActivityEvent Event(ProjectType type, string change) => new()
    {
        Kind = ActivityEventKinds.ProjectTypeChanged,
        OccurredAt = clock.UtcNow,
        ActorId = currentUser.Id,
        SubjectType = SubjectType,
        SubjectId = type.Id,
        Payload = JsonSerializer.Serialize(new { change, name = type.Name }),
    };

    private async Task<IReadOnlyList<ProjectTypeResponse>> DescribeAsync(IReadOnlyList<ProjectType> list, CancellationToken cancellationToken)
    {
        var used = await types.UsedIdsAsync(cancellationToken);
        return list.Select(t => ToResponse(t, used.Contains(t.Id))).ToList();
    }

    private static ProjectTypeResponse ToResponse(ProjectType type, bool inUse)
        => new(type.Id, type.Name, type.Position, type.ArchivedAt is not null, inUse);
}
