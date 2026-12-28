using System.Text.Json;
using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Auth;
using ID_Indetails.api.Business.Execution;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Execution;
using ID_Indetails.api.DTO.Response.Execution;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Activity.Abstraction;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Execution.Abstraction;
using ID_Indetails.api.Services.Auth.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Execution.Abstraction;

namespace ID_Indetails.api.Services.Execution.Implementation;

/// <summary>Execution's work types (<see cref="WorkTypeRules"/>).</summary>
public sealed class WorkTypeService(
    ICurrentUser currentUser,
    IPermissionService permissions,
    IWorkTypeRepository types,
    IActivityEventRepository activity,
    IUnitOfWork unitOfWork,
    IClock clock) : IWorkTypeService
{
    private const string SubjectType = "work_type";

    public async Task<IReadOnlyList<WorkTypeResponse>> ListAsync(bool includeArchived, CancellationToken cancellationToken = default)
    {
        var actor = await permissions.GetAccessAsync(currentUser.Id, cancellationToken);
        if (!actor.CanSee(DomainCodes.Execution))
        {
            throw new NotFoundException("Domain not found.");
        }

        if (includeArchived)
        {
            actor.Require(PermissionCodes.SiteProgressManage);
        }

        return await DescribeAsync(await types.ListAsync(includeArchived, cancellationToken), cancellationToken);
    }

    public async Task<WorkTypeResponse> AddAsync(WorkTypeRequest request, CancellationToken cancellationToken = default)
    {
        var name = request.Name.Trim();
        await EnsureNameFreeAsync(name, null, cancellationToken);

        var type = new WorkType
        {
            Name = name,
            Position = WorkTypeRules.NextPosition((await types.ListAsync(true, cancellationToken)).Select(t => t.Position)),
            CreatedAt = clock.UtcNow,
        };
        types.Add(type);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        activity.Add(Event(type, "added"));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToResponse(type, inUse: false);
    }

    public async Task<WorkTypeResponse> RenameAsync(long id, WorkTypeRequest request, CancellationToken cancellationToken = default)
    {
        var type = await FindAsync(id, cancellationToken);
        var name = request.Name.Trim();
        await EnsureNameFreeAsync(name, id, cancellationToken);

        type.Name = name;
        activity.Add(Event(type, "renamed"));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToResponse(type, await types.InUseAsync(type.Id, cancellationToken));
    }

    public async Task<WorkTypeResponse> ArchiveAsync(long id, CancellationToken cancellationToken = default)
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

    public async Task<WorkTypeResponse> RestoreAsync(long id, CancellationToken cancellationToken = default)
    {
        var type = await FindAsync(id, cancellationToken);
        if (type.ArchivedAt is not null)
        {
            type.ArchivedAt = null;
            type.Position = WorkTypeRules.NextPosition((await types.ListAsync(true, cancellationToken)).Select(t => t.Position));
            activity.Add(Event(type, "restored"));
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return ToResponse(type, await types.InUseAsync(type.Id, cancellationToken));
    }

    public async Task DeleteAsync(long id, CancellationToken cancellationToken = default)
    {
        var type = await FindAsync(id, cancellationToken);
        WorkTypeRules.CheckDeletable(await types.InUseAsync(id, cancellationToken)).ThrowIfDenied();

        // the event keeps the name: the type itself is gone
        activity.Add(Event(type, "deleted"));
        types.Remove(type);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<WorkTypeResponse>> OrderAsync(WorkTypeOrderRequest request, CancellationToken cancellationToken = default)
    {
        var all = await types.ListAsync(true, cancellationToken);
        var active = all.Where(t => t.ArchivedAt is null).ToList();
        WorkTypeRules.CheckOrder(active.Select(t => t.Id), request.Ids).ThrowIfDenied();

        var byId = active.ToDictionary(t => t.Id);
        for (var index = 0; index < request.Ids.Count; index++)
        {
            byId[request.Ids[index]].Position = index + 1;
        }

        activity.Add(Event(null, "reordered"));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await DescribeAsync(await types.ListAsync(true, cancellationToken), cancellationToken);
    }

    private async Task<WorkType> FindAsync(long id, CancellationToken cancellationToken)
        => await types.GetForUpdateAsync(id, cancellationToken) ?? throw new NotFoundException("Work type not found.");

    private async Task EnsureNameFreeAsync(string name, long? exceptId, CancellationToken cancellationToken)
    {
        if (await types.NameTakenAsync(name, exceptId, cancellationToken))
        {
            throw new ConflictException(ErrorCodes.WorkTypeTaken, "There is already a work type with this name.");
        }
    }

    private ActivityEvent Event(WorkType? type, string change) => new()
    {
        DomainCode = DomainCodes.Execution,
        Kind = ActivityEventKinds.WorkTypeChanged,
        OccurredAt = clock.UtcNow,
        ActorId = currentUser.Id,
        SubjectType = SubjectType,
        SubjectId = type?.Id,
        Payload = JsonSerializer.Serialize(new { change, name = type?.Name }),
    };

    private async Task<IReadOnlyList<WorkTypeResponse>> DescribeAsync(IReadOnlyList<WorkType> list, CancellationToken cancellationToken)
    {
        var used = await types.UsedIdsAsync(cancellationToken);
        return list.Select(t => ToResponse(t, used.Contains(t.Id))).ToList();
    }

    private static WorkTypeResponse ToResponse(WorkType type, bool inUse)
        => new(type.Id, type.Name, type.Position, type.ArchivedAt is not null, inUse);
}
