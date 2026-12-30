using ID_Indetails.api.Business.Activity;
using ID_Indetails.api.Business.Clients;
using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Activity.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.Activity.Implementation;

public sealed class ActivityFeedRepository(IdIndetailsDbContext db) : IActivityFeedRepository
{
    public async Task<(IReadOnlyList<FeedEvent> Items, int TotalCount)> SearchAsync(
        ActivityFeedSearch search,
        CancellationToken cancellationToken = default)
    {
        var query = Filter(search);
        var total = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderByDescending(e => e.OccurredAt)
            .ThenByDescending(e => e.Id)
            .Skip((search.Page - 1) * search.PageSize)
            .Take(search.PageSize)
            .ToListAsync(cancellationToken);
        return (await ToFeedAsync(rows, cancellationToken), total);
    }

    public async Task<IReadOnlyList<(string Kind, int Count)>> CountByKindAsync(ActivityFeedSearch search, CancellationToken cancellationToken = default)
        => (await Filter(search)
                .GroupBy(e => e.Kind)
                .Select(g => new { Kind = g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken))
            .Select(k => (k.Kind, k.Count))
            .ToList();

    private IQueryable<ActivityEvent> Filter(ActivityFeedSearch search)
    {
        var domains = search.Domains.ToList();
        var query = db.ActivityEvents.AsNoTracking()
            .Where(e => (e.DomainCode != null && domains.Contains(e.DomainCode)) || (search.WithCompany && e.DomainCode == null));

        if (search.CompanyOnly)
        {
            query = query.Where(e => e.DomainCode == null);
        }

        if (search.Kinds is { } kinds)
        {
            var kindList = kinds.ToList();
            query = query.Where(e => kindList.Contains(e.Kind));
        }

        if (search.ExcludedKinds.Count > 0)
        {
            var excluded = search.ExcludedKinds.ToList();
            query = query.Where(e => !excluded.Contains(e.Kind));
        }

        if (search.HoursHiddenOf is { Count: > 0 } hidden)
        {
            var hiddenOf = hidden.ToList();
            var work = ActivityGroups.KindsOf(ActivityGroup.Work).ToList();
            query = query.Where(e => e.DomainCode == null || !hiddenOf.Contains(e.DomainCode) || !work.Contains(e.Kind));
        }

        if (search.ProjectId is { } projectId)
        {
            query = query.Where(e => e.ProjectId == projectId);
        }

        if (search.ClientId is { } clientId)
        {
            query = query.Where(e => e.ClientId == clientId
                || (e.SubjectType == ClientSubject && e.SubjectId == clientId)
                || db.Projects.Any(p => p.Id == e.ProjectId && p.ClientId == clientId));
        }

        if (search.InternalOnly)
        {
            query = query.Where(e => e.ProjectId != null && db.Projects.Any(p => p.Id == e.ProjectId && p.ClientId == null));
        }

        if (search.ActorId is { } actorId)
        {
            query = query.Where(e => e.ActorId == actorId);
        }

        if (search.FromUtc is { } fromUtc)
        {
            query = query.Where(e => e.OccurredAt >= fromUtc);
        }

        if (search.ToUtc is { } toUtc)
        {
            query = query.Where(e => e.OccurredAt < toUtc);
        }

        return query;
    }

    private async Task<IReadOnlyList<FeedEvent>> ToFeedAsync(List<ActivityEvent> rows, CancellationToken cancellationToken)
    {

        var actorIds = rows.Where(e => e.ActorId != null).Select(e => e.ActorId!.Value).Distinct().ToList();
        var projectIds = rows.Where(e => e.ProjectId != null).Select(e => e.ProjectId!.Value).Distinct().ToList();
        var actors = (await db.Users.AsNoTracking()
                .Where(u => actorIds.Contains(u.Id))
                .Select(u => new { u.Id, u.FirstName, u.LastName, u.Email })
                .ToListAsync(cancellationToken))
            .ToDictionary(u => u.Id, u => PersonName.Of(u.FirstName, u.LastName, u.Email));
        var projects = await db.Projects.AsNoTracking()
            .Where(p => projectIds.Contains(p.Id))
            .Select(p => new { p.Id, p.Title, p.ClientId, ClientName = p.Client != null ? p.Client.Name : null, ClientOrganisation = p.Client != null ? p.Client.Organisation : null })
            .ToDictionaryAsync(p => p.Id, cancellationToken);
        var clientIds = rows.Select(OwnClientId).OfType<long>().Distinct().ToList();
        var clients = await db.Clients.AsNoTracking()
            .Where(c => clientIds.Contains(c.Id))
            .Select(c => new { c.Id, c.Name, c.Organisation })
            .ToDictionaryAsync(c => c.Id, c => ClientRules.DisplayName(c.Name, c.Organisation), cancellationToken);

        var items = rows.Select(e =>
        {
            var project = e.ProjectId is { } p ? projects.GetValueOrDefault(p) : null;
            var own = OwnClientId(e);
            var clientId = own ?? project?.ClientId;
            var clientName = own is { } c ? clients.GetValueOrDefault(c)
                : project?.ClientName is { } name ? ClientRules.DisplayName(name, project.ClientOrganisation) : null;
            return new FeedEvent(
                e.Id,
                e.Kind,
                e.DomainCode,
                e.OccurredAt,
                e.ActorId,
                e.ActorId is { } a ? actors.GetValueOrDefault(a) : null,
                e.ProjectId,
                project?.Title,
                clientId,
                clientName,
                e.SubjectType,
                e.SubjectId,
                e.Amount,
                e.PrevAmount,
                e.Payload,
                e.IsDemo);
        }).ToList();

        return items;
    }

    private const string ClientSubject = "client";

    /// <summary>The client an event names itself: its client column, or the client it is about (client_added and the like).</summary>
    private static long? OwnClientId(ActivityEvent e) => e.ClientId ?? (e.SubjectType == ClientSubject ? e.SubjectId : null);
}
