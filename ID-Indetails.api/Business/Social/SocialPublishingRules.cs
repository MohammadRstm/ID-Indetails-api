using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Social;

/// <summary>A block of hours on a weekday, in company time, with how the posts that went out in it did.</summary>
/// <param name="Hour">The block's first hour.</param>
/// <param name="Posts">Everything that went out in it.</param>
/// <param name="Sample">Those that could be compared: read, out 2 days or more, never boosted, with a usual to set them against.</param>
/// <param name="MedianAgainstUsual">The middle post's reach as a multiple of its usual; 1 is usual.</param>
public sealed record SocialSlot(DayOfWeek Weekday, int Hour, int Posts, int Sample, decimal? MedianAgainstUsual, SocialConfidence Confidence);

/// <summary>
/// When and how often to post, from the company's own posts (docs/social-media.md, "Reading the figures"). A post is
/// judged by its reach against the usual for its format at its age, so a reel hour isn't praised for being a reel hour.
/// </summary>
public static class SocialPublishingRules
{
    /// <summary>Hours in a block: an hour each would leave almost every cell with too few posts to say anything.</summary>
    public const int SlotHours = 3;

    /// <summary>How many windows are recommended.</summary>
    public const int MaxWindows = 3;

    /// <summary>How far back the posts behind the blocks go.</summary>
    public const int SlotDays = 365;

    public static int SlotHour(int hour) => hour / SlotHours * SlotHours;

    /// <summary>The blocks something went out in, Monday first. <paramref name="posts"/> carry company time.</summary>
    public static IReadOnlyList<SocialSlot> Slots(IEnumerable<(DateTime PublishedAt, decimal? AgainstUsual)> posts)
        => posts
            .GroupBy(p => (p.PublishedAt.DayOfWeek, Hour: SlotHour(p.PublishedAt.Hour)))
            .OrderBy(g => ((int)g.Key.DayOfWeek + 6) % 7).ThenBy(g => g.Key.Hour)
            .Select(g =>
            {
                var compared = g.Where(p => p.AgainstUsual is not null).Select(p => p.AgainstUsual!.Value).ToList();
                return new SocialSlot(
                    g.Key.DayOfWeek, g.Key.Hour, g.Count(), compared.Count, SocialInsightRules.Median(compared), SocialInsightRules.Confidence(compared.Count));
            })
            .ToList();

    /// <summary>
    /// The blocks worth recommending: enough posts behind them to be at least an early signal, and a middle post that
    /// did no worse than usual. Best first.
    /// </summary>
    public static IReadOnlyList<SocialSlot> Windows(IEnumerable<SocialSlot> slots)
        => slots
            .Where(s => s.Confidence != SocialConfidence.NotEnough && s.MedianAgainstUsual >= 1)
            .OrderByDescending(s => s.MedianAgainstUsual).ThenByDescending(s => s.Sample)
            .Take(MaxWindows)
            .ToList();

    /// <summary>The Monday of a day's week.</summary>
    public static DateOnly WeekStart(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>The most days between one posting day and the next; null with fewer than two.</summary>
    public static int? LongestGapDays(IEnumerable<DateOnly> postDays)
    {
        var days = postDays.Distinct().Order().ToList();
        return days.Count < 2 ? null : days.Zip(days.Skip(1), (a, b) => b.DayNumber - a.DayNumber).Max();
    }

    public static decimal PostsPerWeek(int posts, int spanDays) => spanDays <= 0 ? 0 : Math.Round(posts * 7m / spanDays, 1, MidpointRounding.AwayFromZero);
}
