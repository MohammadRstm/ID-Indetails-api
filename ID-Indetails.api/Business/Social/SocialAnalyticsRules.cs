using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Social;

/// <summary>What a platform says of a published post. A figure it didn't give is null.</summary>
public sealed record MetaPostFigures(long? Reach, long? Views, long? Likes, long? Comments, long? Shares, long? Saves);

/// <summary>What a platform says of an account: its followers now, and its reach and views of the last day.</summary>
public sealed record MetaAccountFigures(long? Followers, long? Reach, long? Views);

/// <summary>
/// The arithmetic of the social media figures (docs/social-media.md, "Analytics"). Pure. Hourline adds nothing to what
/// the platforms report: it sums interactions, adds posts up, and says how followers moved.
/// </summary>
public static class SocialAnalyticsRules
{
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
