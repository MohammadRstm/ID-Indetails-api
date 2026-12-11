using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Social;

/// <summary>
/// What social media led to, step by step (docs/social-media.md, "The funnel"): each tagged link's posts, the website
/// visits it brought, the enquiries that arrived by it and the clients they became. Every step is counted its own way
/// by its own system, so the steps sit side by side and are never divided into one another.
/// </summary>
public static class SocialOutcomeRules
{
    public sealed record PostOut(long? CampaignId, long? Reach);

    public sealed record Visit(string Source, string Campaign, int Sessions, int Visitors, int ContactSends);

    public sealed record Enquiry(string? Source, string? Campaign, long? ClientId);

    /// <param name="CampaignId">Null for the bio link.</param>
    /// <param name="PostReach">The reach of its posts added up, so someone who saw two of them counts twice; null when none was read.</param>
    /// <param name="Clients">The clients its enquiries became, each once.</param>
    public sealed record Line(
        long? CampaignId, int PostsOut, long? PostReach, int Sessions, int Visitors, int ContactSends, int Enquiries, IReadOnlyList<long> Clients);

    /// <param name="Untraced">Enquiries whose link Hourline didn't tag: where they came from isn't known.</param>
    public sealed record Outcome(IReadOnlyList<Line> Lines, int Untraced, IReadOnlyList<long> UntracedClients);

    /// <summary>
    /// A line for every campaign that had a post out, a visit or an enquiry, and one for the bio link when it had a visit
    /// or an enquiry. With a platform, only that platform's visits and enquiries count; an untraced enquiry has none, so
    /// it is counted whatever the platform.
    /// </summary>
    public static Outcome Of(
        IReadOnlyCollection<PostOut> posts, IReadOnlyCollection<Visit> visits, IReadOnlyCollection<Enquiry> enquiries, SocialPlatform? platform)
    {
        bool On(string? source) => platform is null || (source is not null && SocialLinkRules.PlatformOf(source) == platform);

        var ours = visits.Where(v => SocialLinkRules.IsOurs(v.Campaign) && On(v.Source)).ToLookup(v => SocialLinkRules.CampaignOf(v.Campaign));
        var traced = enquiries.Where(e => SocialLinkRules.IsOurs(e.Campaign) && On(e.Source)).ToLookup(e => SocialLinkRules.CampaignOf(e.Campaign));
        var untraced = enquiries.Where(e => !SocialLinkRules.IsOurs(e.Campaign)).ToList();
        var went = posts.Where(p => p.CampaignId is not null).ToLookup(p => p.CampaignId);

        var keys = went.Select(g => g.Key).Concat(ours.Select(g => g.Key)).Concat(traced.Select(g => g.Key)).Distinct();
        var lines = keys
            .Select(key =>
            {
                var read = went[key].Where(p => p.Reach is not null).ToList();
                return new Line(
                    key, went[key].Count(), read.Count > 0 ? read.Sum(p => p.Reach!.Value) : null,
                    ours[key].Sum(v => v.Sessions), ours[key].Sum(v => v.Visitors), ours[key].Sum(v => v.ContactSends),
                    traced[key].Count(), Clients(traced[key]));
            })
            // what came of it first: enquiries, then visits, then posts; the bio link after the campaigns it ties with
            .OrderByDescending(l => l.Enquiries).ThenByDescending(l => l.Sessions).ThenByDescending(l => l.PostsOut)
            .ThenBy(l => l.CampaignId is null).ThenBy(l => l.CampaignId)
            .ToList();
        return new Outcome(lines, untraced.Count, Clients(untraced));
    }

    private static List<long> Clients(IEnumerable<Enquiry> enquiries)
        => enquiries.Where(e => e.ClientId is not null).Select(e => e.ClientId!.Value).Distinct().Order().ToList();
}
