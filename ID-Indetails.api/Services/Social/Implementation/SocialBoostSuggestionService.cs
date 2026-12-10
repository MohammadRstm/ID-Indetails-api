using ID_Indetails.api.Business.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Finance.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// Gathers what <see cref="BoostSuggestionRules"/> ranks: the client projects of the last three years with their agreed
/// revenue from the shared calculator, the published posts of the last 180 days with their latest figures, the project
/// each post shows, and the boosts already made.
/// </summary>
public sealed class SocialBoostSuggestionService(
    ISocialAdsRepository ads,
    ISocialAnalyticsRepository analytics,
    IProjectFinanceService finance,
    SocialAssetViews assets,
    IClock clock) : ISocialBoostSuggestionService
{
    private const int MaxPosts = 400;

    private const int CaptionLength = 160;

    /// <summary>Boosts still running or being made: a post with one isn't suggested.</summary>
    private static readonly SocialAdStatus[] Running = [SocialAdStatus.SettingUp, SocialAdStatus.InReview, SocialAdStatus.Active, SocialAdStatus.Paused];

    public async Task<SocialBoostSuggestionsResponse> GetAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var today = clock.CompanyToday;
        var since = today.AddYears(-BoostSuggestionRules.MarkYears);
        var mark = BoostSuggestionRules.MarkOf(await MarkProjectsAsync(since, cancellationToken));

        var fromUtc = clock.CompanyDayStartUtc(today.AddDays(-BoostSuggestionRules.LookbackDays));
        var posts = await analytics.PublishedPostsAsync(fromUtc, now, MaxPosts, cancellationToken);
        var targets = posts
            .SelectMany(p => p.Targets
                .Where(t => t.Status == SocialTargetStatus.Published && t.Placement != SocialPlacement.Story && t.PublishedAt >= fromUtc)
                .Select(t => (Post: p, Target: t)))
            .ToList();
        var latest = await analytics.LatestPostMetricsAsync(targets.Select(x => x.Target.Id).ToList(), cancellationToken);
        var postProjects = await PostProjectsAsync(posts, cancellationToken);
        var boosted = await BoostedTargetsAsync(now, cancellationToken);

        var candidates = targets.Select(x =>
        {
            var reading = latest.GetValueOrDefault(x.Target.Id);
            return new BoostSuggestionRules.Candidate(
                x.Target.Id,
                x.Post.Id,
                x.Target.Account.Platform,
                clock.ToCompanyDate(x.Target.PublishedAt!.Value),
                reading?.Reach,
                reading is null ? 0 : SocialAnalyticsRules.Interactions(reading.Likes, reading.Comments, reading.Shares, reading.Saves),
                postProjects.GetValueOrDefault(x.Post.Id),
                boosted.Contains(x.Target.Id));
        }).ToList();

        var ranked = BoostSuggestionRules.Rank(candidates, mark, today);
        var byTarget = targets.ToDictionary(x => x.Target.Id);
        var byCandidate = candidates.ToDictionary(c => c.TargetId);
        var expiresAt = assets.PreviewLinksExpireAt();
        var suggestions = new List<SocialBoostSuggestionResponse>(ranked.Count);
        foreach (var s in ranked)
        {
            var (post, target) = byTarget[s.TargetId];
            var candidate = byCandidate[s.TargetId];
            var first = post.Media.OrderBy(m => m.Position).FirstOrDefault()?.Asset;
            suggestions.Add(new SocialBoostSuggestionResponse(
                post.Id,
                target.Id,
                s.Platform,
                target.Placement,
                s.Score,
                candidate.PublishedOn,
                post.Caption.Length <= CaptionLength ? post.Caption : post.Caption[..CaptionLength],
                first is null ? null : await assets.PreviewUrlAsync(first.ThumbKey, $"{first.Name}.webp", "image/webp", expiresAt, cancellationToken),
                target.Permalink,
                s.ProjectId,
                candidate.Project?.Title,
                s.TypeName,
                candidate.Reach,
                candidate.Interactions,
                s.Reasons,
                s.Countries));
        }

        return new SocialBoostSuggestionsResponse(
            since,
            mark.Projects,
            mark.WithoutType,
            mark.WithoutArea,
            mark.ClientsWithoutCountry,
            mark.Types.Select(t => new SocialMarkTypeResponse(t.TypeId, t.Name, t.Projects, t.Weight, t.UsualAreaFrom, t.UsualAreaTo, t.Countries, t.InMark)).ToList(),
            suggestions,
            await analytics.LastReadAtAsync(cancellationToken),
            expiresAt);
    }

    private async Task<IReadOnlyList<BoostSuggestionRules.MarkProject>> MarkProjectsAsync(DateOnly since, CancellationToken cancellationToken)
    {
        var projects = await ads.MarkProjectsAsync(since, clock.CompanyDayStartUtc(since), cancellationToken);
        IReadOnlyDictionary<long, ProjectFinancials> financials = projects.Count == 0
            ? new Dictionary<long, ProjectFinancials>()
            : await finance.GetAsync(projects, cancellationToken);
        return projects.Select(p => new BoostSuggestionRules.MarkProject(
            p.Id,
            p.ClientId,
            p.ProjectTypeId,
            p.ProjectType?.Name,
            p.AreaM2,
            financials.TryGetValue(p.Id, out var m) ? m.Summary.Revenue : 0,
            p.Client?.CountryCode)).ToList();
    }

    /// <summary>Each post's project: its campaign's, else the one most of its pictures came from.</summary>
    private async Task<IReadOnlyDictionary<long, BoostSuggestionRules.PostProject>> PostProjectsAsync(IReadOnlyList<SocialPost> posts, CancellationToken cancellationToken)
    {
        var campaigns = await ads.CampaignProjectsAsync(posts.Where(p => p.CampaignId is not null).Select(p => p.CampaignId!.Value).Distinct().ToList(), cancellationToken);
        var chosen = new Dictionary<long, long>();
        foreach (var post in posts)
        {
            if (post.CampaignId is { } campaignId && campaigns.TryGetValue(campaignId, out var fromCampaign))
            {
                chosen[post.Id] = fromCampaign;
                continue;
            }

            var fromPictures = post.Media
                .Where(m => m.Asset?.ProjectId is not null)
                .GroupBy(m => m.Asset!.ProjectId!.Value)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Min(m => m.Position))
                .Select(g => (long?)g.Key)
                .FirstOrDefault();
            if (fromPictures is { } projectId)
            {
                chosen[post.Id] = projectId;
            }
        }

        var projects = (await ads.ProjectsAsync(chosen.Values.Distinct().ToList(), cancellationToken)).ToDictionary(p => p.Id);
        return chosen
            .Where(c => projects.ContainsKey(c.Value))
            .ToDictionary(c => c.Key, c =>
            {
                var p = projects[c.Value];
                return new BoostSuggestionRules.PostProject(p.Id, p.Title, p.ProjectTypeId, p.AreaM2);
            });
    }

    /// <summary>The posts' places boosted now or within the last 30 days.</summary>
    private async Task<IReadOnlySet<long>> BoostedTargetsAsync(DateTime now, CancellationToken cancellationToken)
    {
        var after = now.AddDays(-BoostSuggestionRules.BoostedDays);
        return (await ads.ListCampaignsAsync(cancellationToken: cancellationToken))
            .Where(c => c.TargetId is not null
                && (Running.Contains(c.Status) || c.CreatedAt >= after || c.EndsAt >= after))
            .Select(c => c.TargetId!.Value)
            .ToHashSet();
    }
}
