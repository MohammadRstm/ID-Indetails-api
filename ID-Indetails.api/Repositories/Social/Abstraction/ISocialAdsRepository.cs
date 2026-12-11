using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.Social.Abstraction;

/// <summary>A day's ad spend in one currency, as the company overview counts it.</summary>
public sealed record SocialAdSpend(DateOnly Day, string Currency, decimal Amount);

/// <summary>Which leads a list shows, newest first.</summary>
public sealed record SocialLeadFilter(SocialLeadStatus? Status, long? CampaignId, string? Search, int Skip, int Take);

public interface ISocialAdsRepository
{
    /// <summary>Every campaign, with the post place a boost promotes.</summary>
    Task<IReadOnlyList<SocialAdCampaign>> ListCampaignsAsync(bool forUpdate = false, CancellationToken cancellationToken = default);

    Task<SocialAdCampaign?> GetCampaignAsync(long id, bool forUpdate = false, CancellationToken cancellationToken = default);

    void Add(SocialAdCampaign campaign);

    void Add(SocialAdMetric metric);

    void Add(SocialLead lead);

    Task<SocialAdMetric?> GetMetricAsync(long campaignId, DateOnly day, CancellationToken cancellationToken = default);

    /// <summary>Every campaign's days from <paramref name="from"/> to <paramref name="to"/>, or one campaign's.</summary>
    Task<IReadOnlyList<SocialAdMetric>> MetricsAsync(DateOnly from, DateOnly to, long? campaignId = null, CancellationToken cancellationToken = default);

    /// <summary>What was spent each day, by currency: a company expense.</summary>
    /// <summary>Puts a campaign's parts of one split, from a day on, in place of what was kept for those days.</summary>
    Task ReplaceBreakdownsAsync(
        long campaignId, SocialAdDimension dimension, DateOnly from, IReadOnlyList<SocialAdBreakdown> rows, CancellationToken cancellationToken = default);

    /// <summary>Every campaign's parts over a span of days.</summary>
    Task<IReadOnlyList<SocialAdBreakdown>> BreakdownsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SocialAdSpend>> SpendAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken = default);

    Task<DateTime?> LastReadAtAsync(CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<SocialLead> Leads, int Total)> ListLeadsAsync(SocialLeadFilter filter, CancellationToken cancellationToken = default);

    Task<SocialLead?> GetLeadAsync(long id, bool forUpdate = false, CancellationToken cancellationToken = default);

    /// <summary>Which of Meta's lead ids are already in Hourline.</summary>
    Task<IReadOnlySet<string>> KnownLeadsAsync(IReadOnlyCollection<string> externalIds, CancellationToken cancellationToken = default);

    /// <summary>When the latest lead Hourline has from a form was sent; null when it has none.</summary>
    Task<DateTime?> LatestLeadAsync(string formId, CancellationToken cancellationToken = default);

    Task<int> NewLeadsAsync(CancellationToken cancellationToken = default);

    /// <summary>A post's place with its post and account, to boost. Not tracked.</summary>
    Task<SocialPostTarget?> GetTargetAsync(long targetId, CancellationToken cancellationToken = default);

    Task<bool> ClientExistsAsync(long clientId, CancellationToken cancellationToken = default);

    /// <summary>A person's name as the app shows it; null when there is no such person.</summary>
    Task<string?> PersonNameAsync(long userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Every domain's client projects that started on or after <paramref name="since"/> or finished since, with their
    /// client and type. Not tracked.
    /// </summary>
    Task<IReadOnlyList<Project>> MarkProjectsAsync(DateOnly since, DateTime sinceUtc, CancellationToken cancellationToken = default);

    /// <summary>Each campaign's project: its own, else the one its website project shows.</summary>
    Task<IReadOnlyDictionary<long, long>> CampaignProjectsAsync(IReadOnlyCollection<long> campaignIds, CancellationToken cancellationToken = default);

    /// <summary>These projects with their type. Not tracked.</summary>
    Task<IReadOnlyList<Project>> ProjectsAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default);
}
