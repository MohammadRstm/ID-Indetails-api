using ID_Indetails.api.Business.LeadSearch;
using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.LeadSearch.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.LeadSearch.Implementation;

public sealed class LeadSearchRepository(IdIndetailsDbContext db) : ILeadSearchRepository
{
    public Task<LeadSearchSettings> GetSettingsAsync(bool forUpdate = false, CancellationToken cancellationToken = default)
        => (forUpdate ? db.LeadSearchSettings : db.LeadSearchSettings.AsNoTracking())
            .SingleAsync(s => s.Id == LeadSearchSettings.SingletonId, cancellationToken);

    public async Task<IReadOnlyList<LeadObjective>> ListObjectivesAsync(bool activeOnly, CancellationToken cancellationToken = default)
        => await db.LeadObjectives.AsNoTracking()
            .Where(o => !activeOnly || o.Active)
            .OrderBy(o => o.Code)
            .ToListAsync(cancellationToken);

    public Task<LeadObjective?> GetObjectiveAsync(long id, bool forUpdate = false, CancellationToken cancellationToken = default)
        => (forUpdate ? db.LeadObjectives : db.LeadObjectives.AsNoTracking()).SingleOrDefaultAsync(o => o.Id == id, cancellationToken);

    public Task<bool> ObjectiveCodeTakenAsync(string code, long? exceptId, CancellationToken cancellationToken = default)
        => db.LeadObjectives.AnyAsync(o => o.Code == code && o.Id != exceptId, cancellationToken);

    public void AddObjective(LeadObjective objective) => db.LeadObjectives.Add(objective);

    public void RemoveObjective(LeadObjective objective) => db.LeadObjectives.Remove(objective);

    public void AddRun(LeadSearchRun run) => db.LeadSearchRuns.Add(run);

    public Task<LeadSearchRun?> GetRunAsync(long id, bool forUpdate = false, CancellationToken cancellationToken = default)
        => (forUpdate ? db.LeadSearchRuns : db.LeadSearchRuns.AsNoTracking()).SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<(IReadOnlyList<LeadSearchRun> Items, int Total)> ListRunsAsync(int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var total = await db.LeadSearchRuns.CountAsync(cancellationToken);
        var items = await db.LeadSearchRuns.AsNoTracking()
            .OrderByDescending(r => r.QueuedAt).ThenByDescending(r => r.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public Task<LeadSearchRun?> ActiveRunAsync(CancellationToken cancellationToken = default)
        => db.LeadSearchRuns.AsNoTracking()
            .Where(r => r.Status == ResearchSearchStatus.Queued || r.Status == ResearchSearchStatus.Running)
            .OrderBy(r => r.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<LeadSearchRun?> NextQueuedRunAsync(CancellationToken cancellationToken = default)
        => db.LeadSearchRuns
            .Where(r => r.Status == ResearchSearchStatus.Queued)
            .OrderBy(r => r.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<LeadSearchRun>> RunningRunsAsync(CancellationToken cancellationToken = default)
        => await db.LeadSearchRuns.Where(r => r.Status == ResearchSearchStatus.Running).ToListAsync(cancellationToken);

    public Task<bool> CancelRequestedAsync(long runId, CancellationToken cancellationToken = default)
        => db.LeadSearchRuns.AnyAsync(r => r.Id == runId && r.CancelRequested, cancellationToken);

    public void AddLead(Lead lead) => db.Leads.Add(lead);

    public void AddHits(IEnumerable<LeadHit> hits) => db.LeadHits.AddRange(hits);

    public void AddEvidence(IEnumerable<LeadEvidence> evidence) => db.LeadEvidence.AddRange(evidence);

    public Task<Lead?> GetLeadAsync(long id, bool forUpdate = false, CancellationToken cancellationToken = default)
        => (forUpdate ? db.Leads : db.Leads.AsNoTracking())
            .Include(l => l.Evidence.OrderBy(e => e.Id))
            .SingleOrDefaultAsync(l => l.Id == id, cancellationToken);

    public async Task<(IReadOnlyList<Lead> Items, int Total)> ListLeadsAsync(LeadFilter filter, CancellationToken cancellationToken = default)
    {
        var today = filter.Today;
        var leads = db.Leads.AsNoTracking();
        if (filter.Market is { } market) leads = leads.Where(l => l.Market == market);
        if (filter.Language is { } language) leads = leads.Where(l => l.Language == language);
        if (filter.Status is { } status) leads = leads.Where(l => l.Status == status);
        if (filter.DeadlineBefore is { } before) leads = leads.Where(l => l.Deadline != null && l.Deadline < before);

        // a qualified lead whose deadline has passed reads as expired
        leads = filter.Label switch
        {
            LeadLabel.Expired => leads.Where(l => l.Label == LeadLabel.Expired
                || ((l.Label == LeadLabel.QualifiedExplicit || l.Label == LeadLabel.QualifiedIndirect) && l.Deadline != null && l.Deadline < today)),
            LeadLabel.QualifiedExplicit or LeadLabel.QualifiedIndirect => leads.Where(l => l.Label == filter.Label
                && (l.Deadline == null || l.Deadline >= today)),
            { } label => leads.Where(l => l.Label == label),
            null => leads,
        };

        if (!filter.IncludeHidden)
        {
            if (filter.Label is null)
            {
                leads = leads.Where(l => l.Label != LeadLabel.Expired && (l.Deadline == null || l.Deadline >= today
                    || (l.Label != LeadLabel.QualifiedExplicit && l.Label != LeadLabel.QualifiedIndirect)));
            }

            if (filter.Status is null) leads = leads.Where(l => l.Status != LeadStatus.Dismissed);
        }

        var total = await leads.CountAsync(cancellationToken);
        var items = await leads
            .OrderBy(l => l.Deadline == null).ThenBy(l => l.Deadline).ThenByDescending(l => l.Score).ThenByDescending(l => l.Id)
            .Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize)
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public async Task<IReadOnlyDictionary<string, long>> LeadIdsByHashAsync(
        IReadOnlyCollection<string> hashes, CancellationToken cancellationToken = default)
    {
        if (hashes.Count == 0) return new Dictionary<string, long>();
        return await db.Leads.AsNoTracking()
            .Where(l => hashes.Contains(l.UrlHash))
            .ToDictionaryAsync(l => l.UrlHash, l => l.Id, cancellationToken);
    }

    public async Task<IReadOnlyList<LeadHitRow>> HitsOfLeadAsync(long leadId, CancellationToken cancellationToken = default)
        => await (from hit in db.LeadHits.AsNoTracking()
                  join objective in db.LeadObjectives.AsNoTracking() on hit.ObjectiveId equals objective.Id
                  where hit.LeadId == leadId
                  orderby hit.RunId descending, objective.Code
                  select new LeadHitRow(hit.RunId, objective.Code, hit.Approach))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ClientIdentity>> ClientIdentitiesAsync(CancellationToken cancellationToken = default)
    {
        var clients = await db.Clients.AsNoTracking()
            .Select(c => new
            {
                c.Id,
                c.Name,
                c.Organisation,
                Contacts = c.Contacts.Select(x => new { x.Kind, x.NormalizedValue }).ToList(),
            })
            .ToListAsync(cancellationToken);
        return clients
            .Select(c => LeadClientMatching.Identity(
                c.Id,
                c.Name,
                c.Organisation,
                c.Contacts.Where(x => x.Kind == ContactKind.Email).Select(x => x.NormalizedValue),
                c.Contacts.Where(x => x.Kind == ContactKind.Phone).Select(x => x.NormalizedValue)))
            .ToList();
    }

    public async Task<IReadOnlyDictionary<long, MatchedClient>> MatchedClientsAsync(
        IReadOnlyCollection<long> clientIds, CancellationToken cancellationToken = default)
    {
        if (clientIds.Count == 0) return new Dictionary<long, MatchedClient>();
        return await db.Clients.AsNoTracking()
            .Where(c => clientIds.Contains(c.Id))
            .Select(c => new MatchedClient(c.Id, c.DomainCode, c.Name, c.Organisation))
            .ToDictionaryAsync(c => c.Id, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<long, string>> NamesAsync(IReadOnlyCollection<long> userIds, CancellationToken cancellationToken = default)
        => userIds.Count == 0
            ? new Dictionary<long, string>()
            : await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => (u.FirstName + " " + u.LastName).Trim(), cancellationToken);
}
