using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Social.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.Social.Implementation;

public sealed class SocialPlanRunRepository(IdIndetailsDbContext db) : ISocialPlanRunRepository
{
    public void Add(SocialPlanRun run) => db.SocialPlanRuns.Add(run);

    public Task<SocialPlanRun?> GetAsync(long id, CancellationToken cancellationToken = default)
        => db.SocialPlanRuns.AsNoTracking()
            .Include(r => r.Campaigns.OrderBy(c => c.Position))
            .SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<SocialPlanRun?> LatestAsync(CancellationToken cancellationToken = default)
        => db.SocialPlanRuns.AsNoTracking()
            .Include(r => r.Campaigns.OrderBy(c => c.Position))
            .OrderByDescending(r => r.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<bool> AnyGoingOnAsync(CancellationToken cancellationToken = default)
        => db.SocialPlanRuns.AnyAsync(r => r.Status == SocialPlanRunStatus.Queued || r.Status == SocialPlanRunStatus.Running, cancellationToken);

    public async Task<long?> NextQueuedAsync(CancellationToken cancellationToken = default)
        => await db.SocialPlanRuns.AsNoTracking()
            .Where(r => r.Status == SocialPlanRunStatus.Queued)
            .OrderBy(r => r.Id)
            .Select(r => (long?)r.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<long>> RunningAsync(CancellationToken cancellationToken = default)
        => await db.SocialPlanRuns.AsNoTracking()
            .Where(r => r.Status == SocialPlanRunStatus.Running)
            .Select(r => r.Id)
            .ToListAsync(cancellationToken);

    public async Task<SocialPlanRunStatus?> StatusAsync(long id, CancellationToken cancellationToken = default)
        => await db.SocialPlanRuns.AsNoTracking()
            .Where(r => r.Id == id)
            .Select(r => (SocialPlanRunStatus?)r.Status)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<long, string>> CampaignNamesAsync(IReadOnlyCollection<long> campaignIds, CancellationToken cancellationToken = default)
        => await db.SocialCampaigns.AsNoTracking()
            .Where(c => campaignIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);

    public async Task<IReadOnlyList<decimal>> RecentCampaignCostsAsync(int take, CancellationToken cancellationToken = default)
        => await db.SocialPlanRunCampaigns.AsNoTracking()
            .Where(c => c.FinishedAt != null && c.CostUsd > 0)
            .OrderByDescending(c => c.FinishedAt).ThenByDescending(c => c.Id)
            .Select(c => c.CostUsd)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<bool> StartRunAsync(long id, DateTime now, CancellationToken cancellationToken = default)
        => await db.SocialPlanRuns
            .Where(r => r.Id == id && r.Status == SocialPlanRunStatus.Queued)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, SocialPlanRunStatus.Running).SetProperty(r => r.StartedAt, now), cancellationToken) == 1;

    public async Task<bool> StopQueuedAsync(long id, DateTime now, CancellationToken cancellationToken = default)
        => await db.SocialPlanRuns
            .Where(r => r.Id == id && r.Status == SocialPlanRunStatus.Queued)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, SocialPlanRunStatus.Stopped).SetProperty(r => r.FinishedAt, now), cancellationToken) == 1;

    public async Task<bool> StopRunningAsync(long id, CancellationToken cancellationToken = default)
        => await db.SocialPlanRuns
            .Where(r => r.Id == id && r.Status == SocialPlanRunStatus.Running)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, SocialPlanRunStatus.Stopped), cancellationToken) == 1;

    public async Task<bool> EndRunAsync(long id, SocialPlanRunStatus status, CancellationToken cancellationToken = default)
        => await db.SocialPlanRuns
            .Where(r => r.Id == id && r.Status == SocialPlanRunStatus.Running)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, status), cancellationToken) == 1;

    public Task MarkFinishedAsync(long id, DateTime now, CancellationToken cancellationToken = default)
        => db.SocialPlanRuns
            .Where(r => r.Id == id && r.FinishedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.FinishedAt, now), cancellationToken);

    public async Task<bool> StartCampaignAsync(long rowId, DateTime now, CancellationToken cancellationToken = default)
        => await db.SocialPlanRunCampaigns
            .Where(c => c.Id == rowId && c.Status == SocialPlanCampaignStatus.Queued)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, SocialPlanCampaignStatus.Running).SetProperty(c => c.StartedAt, now), cancellationToken) == 1;

    public async Task FinishCampaignAsync(
        long runId, long rowId, SocialPlanCampaignStatus status, int postsScheduled, decimal costUsd, string? error, string? summary, DateTime now,
        CancellationToken cancellationToken = default)
    {
        var cutError = SocialPlanRules.Cut(error, SocialPlanRules.MaxErrorLength);
        var cutSummary = SocialPlanRules.Cut(summary, SocialPlanRules.MaxSummaryLength);
        await db.SocialPlanRunCampaigns
            .Where(c => c.Id == rowId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(c => c.Status, status)
                .SetProperty(c => c.PostsScheduled, postsScheduled)
                .SetProperty(c => c.CostUsd, costUsd)
                .SetProperty(c => c.Error, cutError)
                .SetProperty(c => c.Summary, cutSummary)
                .SetProperty(c => c.FinishedAt, now), cancellationToken);
        if (costUsd != 0)
        {
            await db.SocialPlanRuns
                .Where(r => r.Id == runId)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.CostUsd, r => r.CostUsd + costUsd), cancellationToken);
        }
    }

    public Task EndCampaignsAsync(
        long runId, SocialPlanCampaignStatus from, SocialPlanCampaignStatus to, string? error, DateTime now, CancellationToken cancellationToken = default)
    {
        var cutError = SocialPlanRules.Cut(error, SocialPlanRules.MaxErrorLength);
        return db.SocialPlanRunCampaigns
            .Where(c => c.RunId == runId && c.Status == from)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, to).SetProperty(c => c.Error, cutError).SetProperty(c => c.FinishedAt, now), cancellationToken);
    }

    public Task<int> PostsScheduledAsync(long campaignId, long userId, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
        => db.SocialPosts.AsNoTracking()
            .CountAsync(p => p.CampaignId == campaignId && p.CreatedById == userId && p.ByProton && p.DeletedAt == null
                && p.Status == SocialPostStatus.Scheduled && p.CreatedAt >= fromUtc && p.CreatedAt <= toUtc, cancellationToken);
}
