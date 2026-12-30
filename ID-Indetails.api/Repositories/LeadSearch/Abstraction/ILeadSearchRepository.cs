using ID_Indetails.api.Business.LeadSearch;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.LeadSearch.Abstraction;

/// <summary>
/// What the leads list is narrowed to. A lead is hidden unless <paramref name="IncludeHidden"/> is set or the filter asks
/// for it: an expired lead (labelled so, or qualified with a deadline before <paramref name="Today"/>) or a dismissed one.
/// </summary>
public sealed record LeadFilter(
    string? Market, string? Language, LeadLabel? Label, LeadStatus? Status, DateOnly? DeadlineBefore, bool IncludeHidden,
    DateOnly Today, int Page, int PageSize);

/// <summary>A search and objective that found a lead.</summary>
public sealed record LeadHitRow(long RunId, string ObjectiveCode, LeadApproach Approach);

/// <summary>A client a lead matched, as the API needs it to decide who may see its name.</summary>
public sealed record MatchedClient(long Id, string DomainCode, string Name, string? Organisation);

/// <summary>Lead Search's settings, objectives, searches and leads.</summary>
public interface ILeadSearchRepository
{
    Task<LeadSearchSettings> GetSettingsAsync(bool forUpdate = false, CancellationToken cancellationToken = default);

    /// <summary>The objectives, by code. Untracked.</summary>
    Task<IReadOnlyList<LeadObjective>> ListObjectivesAsync(bool activeOnly, CancellationToken cancellationToken = default);

    Task<LeadObjective?> GetObjectiveAsync(long id, bool forUpdate = false, CancellationToken cancellationToken = default);

    Task<bool> ObjectiveCodeTakenAsync(string code, long? exceptId, CancellationToken cancellationToken = default);

    void AddObjective(LeadObjective objective);

    void RemoveObjective(LeadObjective objective);

    void AddRun(LeadSearchRun run);

    Task<LeadSearchRun?> GetRunAsync(long id, bool forUpdate = false, CancellationToken cancellationToken = default);

    /// <summary>A page of runs, newest first, and how many there are. Untracked.</summary>
    Task<(IReadOnlyList<LeadSearchRun> Items, int Total)> ListRunsAsync(int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>The run queued or running, if any: one runs at a time. Untracked.</summary>
    Task<LeadSearchRun?> ActiveRunAsync(CancellationToken cancellationToken = default);

    /// <summary>The oldest queued run. Tracked.</summary>
    Task<LeadSearchRun?> NextQueuedRunAsync(CancellationToken cancellationToken = default);

    /// <summary>Runs left running by a server that stopped. Tracked.</summary>
    Task<IReadOnlyList<LeadSearchRun>> RunningRunsAsync(CancellationToken cancellationToken = default);

    Task<bool> CancelRequestedAsync(long runId, CancellationToken cancellationToken = default);

    void AddLead(Lead lead);

    void AddHits(IEnumerable<LeadHit> hits);

    void AddEvidence(IEnumerable<LeadEvidence> evidence);

    /// <summary>A lead with its quotes.</summary>
    Task<Lead?> GetLeadAsync(long id, bool forUpdate = false, CancellationToken cancellationToken = default);

    /// <summary>A page of leads, soonest deadline first (none last), then the highest score, and how many match. Untracked.</summary>
    Task<(IReadOnlyList<Lead> Items, int Total)> ListLeadsAsync(LeadFilter filter, CancellationToken cancellationToken = default);

    /// <summary>The leads already kept for these address hashes, by hash.</summary>
    Task<IReadOnlyDictionary<string, long>> LeadIdsByHashAsync(IReadOnlyCollection<string> hashes, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LeadHitRow>> HitsOfLeadAsync(long leadId, CancellationToken cancellationToken = default);

    /// <summary>
    /// What the client check reads of every client, and nothing more: the name, the organisation, the email addresses and
    /// the phone numbers. It never leaves Hourline.
    /// </summary>
    Task<IReadOnlyList<ClientIdentity>> ClientIdentitiesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<long, MatchedClient>> MatchedClientsAsync(IReadOnlyCollection<long> clientIds, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<long, string>> NamesAsync(IReadOnlyCollection<long> userIds, CancellationToken cancellationToken = default);
}
