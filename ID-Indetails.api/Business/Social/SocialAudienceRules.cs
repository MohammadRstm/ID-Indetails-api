using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Social;

/// <summary>One part of an audience and its share of the parts the platform listed, in hundredths.</summary>
public sealed record SocialShare(string Key, long Value, decimal Share);

/// <summary>An age band split by gender, with the band's share of everyone listed.</summary>
public sealed record SocialAgeBand(string Band, long Women, long Men, long Unknown, decimal Share);

/// <summary>Followers beside everyone else, and the share that were not followers. Null where the platform gave nothing.</summary>
public sealed record SocialFollowSplit(long? Followers, long? NonFollowers, decimal? NonFollowerShare);

/// <summary>
/// Who the audience is, from the weekly snapshots and the daily splits (docs/social-media.md, "Reading the figures").
/// Pure: shares are of the parts the platform listed, which is its top places and never everyone.
/// </summary>
public static class SocialAudienceRules
{
    /// <summary>The platforms describe an audience only once an account has this many followers.</summary>
    public const int FollowersNeeded = 100;

    /// <summary>How many countries and cities a list shows.</summary>
    public const int TopPlaces = 10;

    public const string Follower = "FOLLOWER";
    public const string NonFollower = "NON_FOLLOWER";

    public static decimal? Share(long part, long whole) => whole <= 0 ? null : Math.Round(100m * part / whole, 1, MidpointRounding.AwayFromZero);

    /// <summary>The largest parts first, each with its share of all the parts given.</summary>
    public static IReadOnlyList<SocialShare> Top(IReadOnlyCollection<(string Key, long Value)> parts, int take = TopPlaces)
    {
        var whole = parts.Sum(p => p.Value);
        return parts.Where(p => p.Value > 0)
            .OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal)
            .Take(take)
            .Select(p => new SocialShare(p.Key, p.Value, Share(p.Value, whole) ?? 0))
            .ToList();
    }

    /// <summary>
    /// The platform's "age.gender" parts ("25-34.F") as age bands, youngest first. A gender it doesn't name as F or M
    /// counts as unknown, and a part with no age is left out.
    /// </summary>
    public static IReadOnlyList<SocialAgeBand> AgeBands(IReadOnlyCollection<(string Key, long Value)> parts)
    {
        var split = parts
            .Select(p => (Cut: p.Key.LastIndexOf('.'), p.Key, p.Value))
            .Where(p => p.Cut > 0)
            .Select(p => (Band: p.Key[..p.Cut], Gender: p.Key[(p.Cut + 1)..].ToUpperInvariant(), p.Value))
            .ToList();
        var whole = split.Sum(p => p.Value);
        return split.GroupBy(p => p.Band, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new SocialAgeBand(
                g.Key,
                g.Where(p => p.Gender == "F").Sum(p => p.Value),
                g.Where(p => p.Gender == "M").Sum(p => p.Value),
                g.Where(p => p.Gender is not ("F" or "M")).Sum(p => p.Value),
                Share(g.Sum(p => p.Value), whole) ?? 0))
            .ToList();
    }

    public static SocialFollowSplit Split(long? followers, long? nonFollowers)
        => new(followers, nonFollowers, followers is { } f && nonFollowers is { } n ? Share(n, f + n) : null);

    /// <summary>The average of the days that gave a figure: people overlap between days, so reach is never added up.</summary>
    public static long? DailyAverage(IEnumerable<long?> daily)
    {
        var known = daily.Where(d => d is not null).Select(d => d!.Value).ToList();
        return known.Count == 0 ? null : (long)Math.Round(known.Average(), MidpointRounding.AwayFromZero);
    }

    /// <summary>When the next weekly snapshot is due.</summary>
    public static DateOnly? NextSnapshot(DateOnly? last) => last?.AddDays(SocialAnalyticsRules.AudienceEveryDays);
}
