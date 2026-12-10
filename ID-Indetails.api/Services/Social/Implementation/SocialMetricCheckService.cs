using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// Learns which figures the platforms give the company's own accounts and token, by asking for one of each
/// (docs/social-media.md, "What the platforms give"). It reads only. A figure a platform refuses is a finding, kept
/// with its reason; a platform that can't be reached stops the check, and what was asked until then is kept.
/// </summary>
public sealed class SocialMetricCheckService(
    IMetaClient meta,
    ISocialRepository social,
    ISocialAnalyticsRepository analytics,
    IUnitOfWork unitOfWork,
    IMemoryCache cache,
    IClock clock,
    IOptions<MetaOptions> options) : ISocialMetricCheckService
{
    private const string CheckedKey = "social:analytics:metrics-checked";

    /// <summary>A check asks Meta some eighty questions, from an allowance shared with publishing.</summary>
    private static readonly TimeSpan CheckEvery = TimeSpan.FromMinutes(5);

    /// <summary>How far back a post is looked for to ask about. A story's figures last a day.</summary>
    private static readonly TimeSpan PostsWithin = TimeSpan.FromDays(366);
    private static readonly TimeSpan StoriesWithin = TimeSpan.FromHours(23);

    public async Task<SocialMetricChecksResponse> GetAsync(CancellationToken cancellationToken = default)
        => ToResponse(await analytics.MetricChecksAsync(cancellationToken: cancellationToken));

    public async Task<SocialMetricChecksResponse> RunAsync(CancellationToken cancellationToken = default)
    {
        if (!options.Value.Enabled)
        {
            throw new ServiceUnavailableException(ErrorCodes.SocialNotConfigured, SocialRules.NotConfiguredMessage);
        }

        if (cache.TryGetValue(CheckedKey, out _))
        {
            throw new BusinessRuleException(ErrorCodes.SocialFiguresJustRead, "The platforms were asked a few minutes ago. Try again shortly.");
        }

        cache.Set(CheckedKey, true, CheckEvery);
        var now = clock.UtcNow;
        var kept = (await analytics.MetricChecksAsync(forUpdate: true, cancellationToken)).ToDictionary(c => (c.Level, c.Metric));
        var subjects = await SubjectsAsync(now, cancellationToken);
        string? pageToken = null;
        SocialMetricAnswer? pageRefused = null;
        try
        {
            foreach (var probe in SocialMetricCatalog.All)
            {
                SocialMetricAnswer answer;
                if (!subjects.TryGetValue(probe.Level, out var objectId))
                {
                    answer = new SocialMetricAnswer(SocialMetricStatus.NotAsked, SocialMetricCatalog.NothingToAsk);
                }
                else if (SocialMetricCatalog.PlatformOf(probe.Level) == SocialPlatform.Instagram)
                {
                    answer = await meta.AskMetricAsync(objectId, probe, cancellationToken: cancellationToken);
                }
                else
                {
                    if (pageToken is null && pageRefused is null)
                    {
                        try
                        {
                            pageToken = await meta.GetPageTokenAsync(cancellationToken);
                        }
                        catch (MetaRefusedException refused)
                        {
                            // without the Page's own token nothing of the Page can be asked: that is each figure's answer
                            pageRefused = new SocialMetricAnswer(SocialMetricStatus.Refused, SocialMetricCatalog.Note(refused.Message));
                        }
                    }

                    answer = pageRefused ?? await meta.AskMetricAsync(objectId, probe, pageToken, cancellationToken);
                }

                if (!kept.TryGetValue((probe.Level, probe.Metric), out var check))
                {
                    check = new SocialMetricCheck { Level = probe.Level, Metric = probe.Metric };
                    analytics.Add(check);
                    kept[(probe.Level, probe.Metric)] = check;
                }

                (check.Status, check.Note, check.CheckedAt) = (answer.Status, answer.Note, now);
            }
        }
        catch (ServiceUnavailableException)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            throw;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToResponse(kept.Values);
    }

    /// <summary>What each level is asked about: the account itself, or the latest post of that kind that went out.</summary>
    private async Task<Dictionary<SocialMetricLevel, string>> SubjectsAsync(DateTime now, CancellationToken cancellationToken)
    {
        var subjects = new Dictionary<SocialMetricLevel, string>();
        foreach (var account in (await social.ListAccountsAsync(cancellationToken: cancellationToken)).Where(a => a.Status == SocialAccountStatus.Ok))
        {
            subjects[account.Platform == SocialPlatform.Instagram ? SocialMetricLevel.InstagramAccount : SocialMetricLevel.FacebookPage] = account.ExternalId;
        }

        var stories = (await analytics.TargetsToReadAsync(now - StoriesWithin, cancellationToken)).Where(t => t.Placement == SocialPlacement.Story);
        var others = (await analytics.TargetsToReadAsync(now - PostsWithin, cancellationToken)).Where(t => t.Placement != SocialPlacement.Story);
        // newest first, so the first of each kind is the latest
        foreach (var target in stories.Concat(others))
        {
            var level = SocialMetricCatalog.LevelOf(target.Platform, target.Placement);
            var account = SocialMetricCatalog.PlatformOf(level) == SocialPlatform.Instagram ? SocialMetricLevel.InstagramAccount : SocialMetricLevel.FacebookPage;
            if (subjects.ContainsKey(account))
            {
                subjects.TryAdd(level, target.ExternalId);
            }
        }

        return subjects;
    }

    private SocialMetricChecksResponse ToResponse(IReadOnlyCollection<SocialMetricCheck> checks)
    {
        var found = checks.ToDictionary(c => (c.Level, c.Metric));
        // in the catalogue's order, and only what it still names
        var metrics = SocialMetricCatalog.All
            .Where(p => found.ContainsKey((p.Level, p.Metric)))
            .Select(p => found[(p.Level, p.Metric)])
            .Select(c => new SocialMetricCheckResponse(c.Level, SocialMetricCatalog.PlatformOf(c.Level), c.Metric, c.Status, c.Note))
            .ToList();
        return new SocialMetricChecksResponse(
            options.Value.Enabled,
            checks.Count == 0 ? null : checks.Max(c => c.CheckedAt),
            metrics);
    }
}
