using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Social;

/// <summary>One reading of something that went out: how old it was, and where it stood.</summary>
public sealed record SocialReadingPoint(int AgeDays, long? Reach, long? Views, long Interactions);

/// <summary>What posts like one usually reached at its age, and how many of them say so.</summary>
public sealed record SocialUsual(long? Reach, int Sample);

/// <summary>
/// How the figures are compared (docs/social-media.md, "Reading the figures"): medians, equal ages, sample sizes.
/// Reach counts people, who overlap, so it is never added up here. Pure.
/// </summary>
public static class SocialInsightRules
{
    /// <summary>Younger than this a post's figures are still moving: it is never ranked or compared.</summary>
    public const int SettlingDays = 2;

    /// <summary>Fewer posts than this behind a comparison and it isn't one.</summary>
    public const int EarlySignalFrom = 5;

    public const int ReliableFrom = 15;

    /// <summary>A post this far above what is usual for it stands out; this far below, it fell short.</summary>
    public const decimal AboveFrom = 1.25m;

    public const decimal BelowUntil = 0.8m;

    /// <summary>The ages a post's curve is compared at.</summary>
    public static readonly IReadOnlyList<int> Checkpoints = [1, 3, 7, 28];

    /// <summary>How far back posts like one are looked for.</summary>
    public const int PeerDays = 365;

    /// <summary>A source read longer ago than this is said to be old.</summary>
    public const int StaleAfterDays = 2;

    public static SocialConfidence Confidence(int sample)
        => sample >= ReliableFrom ? SocialConfidence.Reliable : sample >= EarlySignalFrom ? SocialConfidence.EarlySignal : SocialConfidence.NotEnough;

    /// <summary>The middle value, so one post that went everywhere doesn't bend the picture. Null of nothing.</summary>
    public static long? Median(IEnumerable<long> values)
    {
        var sorted = values.Order().ToList();
        return sorted.Count == 0
            ? null
            : sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (long)Math.Round((sorted[(sorted.Count / 2) - 1] + sorted[sorted.Count / 2]) / 2m, MidpointRounding.AwayFromZero);
    }

    public static decimal? Median(IEnumerable<decimal> values)
    {
        var sorted = values.Order().ToList();
        return sorted.Count == 0
            ? null
            : sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : Math.Round((sorted[(sorted.Count / 2) - 1] + sorted[sorted.Count / 2]) / 2m, 2);
    }

    /// <summary>What people did with a post for every hundred it reached. Hourline's own figure; null without a reach.</summary>
    public static decimal? InteractionRate(long interactions, long? reach)
        => reach is > 0 ? Math.Round(interactions * 100m / reach.Value, 2) : null;

    /// <summary>How a figure moved against the span before, in hundredths; null when there is nothing to compare with.</summary>
    public static decimal? ChangePercent(decimal? value, decimal? previous)
        => value is { } now && previous is > 0 ? Math.Round((now - previous.Value) * 100m / previous.Value, 1) : null;

    /// <summary>The span of the same length right before one.</summary>
    public static (DateOnly From, DateOnly To) Previous(DateOnly from, DateOnly to)
        => (from.AddDays(-(to.DayNumber - from.DayNumber + 1)), from.AddDays(-1));

    /// <summary>
    /// Where a post stood at an age: its last reading at or before it. Null when it was never read that young, or (for
    /// a peer) when it hasn't lived that long yet, counting a settled post as old enough for any age.
    /// </summary>
    public static SocialReadingPoint? At(IReadOnlyList<SocialReadingPoint> readings, int ageDays)
    {
        if (readings.Count == 0 || readings.Max(r => r.AgeDays) < Math.Min(ageDays, SocialAnalyticsRules.SettledAfterDays))
        {
            return null;
        }

        return readings.Where(r => r.AgeDays <= ageDays).MaxBy(r => r.AgeDays);
    }

    /// <summary>What posts like one (same account and format, never boosted, never itself) reached at an age.</summary>
    public static SocialUsual Usual(IEnumerable<IReadOnlyList<SocialReadingPoint>> peers, int ageDays)
    {
        var reached = peers.Select(p => At(p, ageDays)?.Reach).Where(r => r is not null).Select(r => r!.Value).ToList();
        return new SocialUsual(Median(reached), reached.Count);
    }

    /// <summary>A post's reach as a multiple of what is usual for it; null when too few posts say what usual is.</summary>
    public static decimal? AgainstUsual(long? reach, SocialUsual usual)
        => reach is { } own && usual is { Reach: > 0, Sample: >= EarlySignalFrom } ? Math.Round((decimal)own / usual.Reach.Value, 2) : null;

    public static SocialStanding Standing(int ageDays, decimal? againstUsual)
        => ageDays < SettlingDays ? SocialStanding.Settling
            : againstUsual is not { } ratio ? SocialStanding.Unknown
            : ratio >= AboveFrom ? SocialStanding.Above
            : ratio <= BelowUntil ? SocialStanding.Below
            : SocialStanding.Usual;

    /// <summary>
    /// An account's reach over a span. The platform's own count when it gives one for exactly this length (the Page's 7
    /// and 28 days, as of the span's last day read); otherwise the average of the days read, and said to be so.
    /// </summary>
    public static (long? Reach, SocialReachKind Kind) Reach(int spanDays, IReadOnlyList<long?> daily, long? reach7d, long? reach28d)
    {
        if (spanDays == 7 && reach7d is not null)
        {
            return (reach7d, SocialReachKind.Period);
        }

        if (spanDays == 28 && reach28d is not null)
        {
            return (reach28d, SocialReachKind.Period);
        }

        var known = daily.Where(d => d is not null).Select(d => d!.Value).ToList();
        return (known.Count == 0 ? null : (long)Math.Round(known.Average(), MidpointRounding.AwayFromZero), SocialReachKind.DailyAverage);
    }

    /// <summary>A count of events over the days read, added up; null when no day gave it.</summary>
    public static long? Sum(IEnumerable<long?> daily)
    {
        var known = daily.Where(d => d is not null).Select(d => d!.Value).ToList();
        return known.Count == 0 ? null : known.Sum();
    }

    public static bool IsStale(DateTime? lastReadAt, DateTime now) => lastReadAt is { } read && now - read > TimeSpan.FromDays(StaleAfterDays);
}

/// <summary>Something that went out, as the comparisons see it.</summary>
public sealed record SocialPeer(long ItemId, long AccountId, SocialItemFormat Format, bool Boosted, IReadOnlyList<SocialReadingPoint> Readings);

/// <summary>The posts others are compared with: the same account and format, never boosted, never the post itself.</summary>
public sealed class SocialPeers(IEnumerable<SocialPeer> items)
{
    private readonly ILookup<(long, SocialItemFormat), SocialPeer> _organic = items.Where(i => !i.Boosted).ToLookup(i => (i.AccountId, i.Format));

    public SocialUsual Usual(long accountId, SocialItemFormat format, long? exceptItemId, int ageDays)
        => SocialInsightRules.Usual(_organic[(accountId, format)].Where(p => p.ItemId != exceptItemId).Select(p => p.Readings), ageDays);
}
