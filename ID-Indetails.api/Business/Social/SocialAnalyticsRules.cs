using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Social;

/// <summary>What a platform says of a published post. A figure it didn't give is null.</summary>
public sealed record MetaPostFigures(long? Reach, long? Views, long? Likes, long? Comments, long? Shares, long? Saves)
{
    public long? Reposts { get; init; }

    public long? ProfileVisits { get; init; }

    public long? Follows { get; init; }

    public long? LinkClicks { get; init; }

    /// <summary>Every click on a Page post.</summary>
    public long? Clicks { get; init; }

    public long? Replies { get; init; }

    // how people moved through a story
    public long? NavForward { get; init; }

    public long? NavBack { get; init; }

    public long? NavExit { get; init; }

    public long? NavNext { get; init; }

    /// <summary>A video's watch time, in milliseconds.</summary>
    public long? WatchMsAvg { get; init; }

    public long? WatchMsTotal { get; init; }

    /// <summary>The share of a reel's plays skipped in its first seconds, as a percentage.</summary>
    public decimal? SkipRate { get; init; }

    public long? Plays { get; init; }
}

/// <summary>What a platform says of an account: its followers now, and its reach and views of the last day.</summary>
public sealed record MetaAccountFigures(long? Followers, long? Reach, long? Views)
{
    public long? Interactions { get; init; }

    public long? AccountsEngaged { get; init; }

    public long? FollowsGained { get; init; }

    public long? Unfollows { get; init; }

    public long? ProfileLinkTaps { get; init; }

    public long? PageViews { get; init; }

    public long? VideoViews { get; init; }

    /// <summary>The people reached over the last 7 and 28 days, counted once each: never the sum of the days.</summary>
    public long? Reach7d { get; init; }

    public long? Reach28d { get; init; }
}

/// <summary>One part of a figure a platform split: the platform's own key for the part, and its count.</summary>
public sealed record MetaPart(string Key, long Value);

/// <summary>
/// The arithmetic of the social media figures (docs/social-media.md, "Analytics"). Pure. Hourline adds nothing to what
/// the platforms report: it sums interactions, adds posts up, and says how followers moved.
/// </summary>
public static class SocialAnalyticsRules
{
    /// <summary>An audience snapshot is taken again once the last one is this old: the platforms give a picture of the month, not of a day.</summary>
    public const int AudienceEveryDays = 7;

    /// <summary>Whether an account's audience is due to be read again.</summary>
    public static bool AudienceDue(DateOnly? lastSnapshot, DateOnly today)
        => lastSnapshot is not { } last || today.DayNumber - last.DayNumber >= AudienceEveryDays;

    /// <summary>The ways Instagram splits an account's figures of a day, as it names them.</summary>
    public static readonly IReadOnlyList<(SocialBreakdownMetric Metric, SocialBreakdownDimension Dimension, string MetaMetric, string MetaBreakdown)> InstagramBreakdowns =
    [
        (SocialBreakdownMetric.Views, SocialBreakdownDimension.ContentType, "views", "media_product_type"),
        (SocialBreakdownMetric.Views, SocialBreakdownDimension.FollowType, "views", "follow_type"),
        (SocialBreakdownMetric.Reach, SocialBreakdownDimension.ContentType, "reach", "media_product_type"),
        (SocialBreakdownMetric.Reach, SocialBreakdownDimension.FollowType, "reach", "follow_type"),
        (SocialBreakdownMetric.Interactions, SocialBreakdownDimension.ContentType, "total_interactions", "media_product_type"),
    ];

    /// <summary>The audiences Instagram describes, and the ways it splits each.</summary>
    public static readonly IReadOnlyList<(SocialAudience Audience, string MetaMetric)> InstagramAudiences =
    [
        (SocialAudience.Followers, "follower_demographics"),
        (SocialAudience.Engaged, "engaged_audience_demographics"),
        (SocialAudience.Reached, "reached_audience_demographics"),
    ];

    public static readonly IReadOnlyList<(SocialAudienceDimension Dimension, string MetaBreakdown)> AudienceSplits =
    [
        (SocialAudienceDimension.Country, "country"),
        (SocialAudienceDimension.City, "city"),
        (SocialAudienceDimension.AgeGender, "age,gender"),
    ];

    /// <summary>The Page's followers by place, which Facebook gives already split.</summary>
    public static readonly IReadOnlyList<(SocialAudienceDimension Dimension, string MetaMetric)> PageAudiences =
    [
        (SocialAudienceDimension.Country, "page_follows_country"),
        (SocialAudienceDimension.City, "page_follows_city"),
    ];

    public const int PartKeyLength = 80;

    /// <summary>
    /// A platform's parts as Hourline keeps them: keys trimmed and cut to the column, one row for each key (the larger
    /// count when a key comes twice), parts with no key dropped.
    /// </summary>
    public static IReadOnlyList<MetaPart> Parts(IEnumerable<MetaPart> parts)
        => parts
            .Select(p => p with { Key = p.Key.Trim() })
            .Where(p => p.Key.Length > 0)
            .Select(p => p.Key.Length <= PartKeyLength ? p : p with { Key = p.Key[..PartKeyLength] })
            .GroupBy(p => p.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => new MetaPart(g.First().Key, g.Max(p => p.Value)))
            .ToList();

    /// <summary>The longest span one look at the figures covers.</summary>
    public const int MaxRangeDays = 366;

    /// <summary>The span looked at when none is given.</summary>
    public const int DefaultRangeDays = 30;

    /// <summary>How many posts the "top posts" list holds.</summary>
    public const int TopPosts = 5;

    /// <summary>What people did with a post: likes, comments, shares and saves. Null figures count as nothing.</summary>
    public static long Interactions(long? likes, long? comments, long? shares, long? saves)
        => (likes ?? 0) + (comments ?? 0) + (shares ?? 0) + (saves ?? 0);

    /// <summary>How a running figure moved over a span: its last reading less its first. Null with fewer than two readings.</summary>
    public static long? Change(IReadOnlyList<long?> readings)
    {
        var known = readings.Where(r => r is not null).Select(r => r!.Value).ToList();
        return known.Count < 2 ? null : known[^1] - known[0];
    }

    /// <summary>The span asked for, or the last thirty days.</summary>
    public static (DateOnly From, DateOnly To) Range(DateOnly? from, DateOnly? to, DateOnly today)
    {
        var last = to ?? today;
        return (from ?? last.AddDays(-(DefaultRangeDays - 1)), last);
    }

    /// <summary>From this age a post's figures hardly move: its reading is the one to compare others with.</summary>
    public const int SettledAfterDays = 28;

    /// <summary>How many whole company days something had been out on a day; never negative.</summary>
    public static int AgeDays(DateOnly publishedOn, DateOnly day) => Math.Max(0, day.DayNumber - publishedOn.DayNumber);

    public static bool IsSettled(int ageDays) => ageDays >= SettledAfterDays;

    /// <summary>What kind of thing a place of a Hourline post is, from where it went and what it carries.</summary>
    public static SocialItemFormat FormatOf(SocialPlacement placement, int mediaCount, bool video) => placement switch
    {
        SocialPlacement.Story => SocialItemFormat.Story,
        SocialPlacement.Reel => SocialItemFormat.Reel,
        _ when mediaCount == 0 => SocialItemFormat.Text,
        _ when video => SocialItemFormat.Video,
        _ when mediaCount > 1 => SocialItemFormat.Carousel,
        _ => SocialItemFormat.Picture,
    };
}
