using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Models;

/// <summary>
/// Something that went out on an account, made in Hourline or not: what every post figure hangs from
/// (docs/social-media.md, "Analytics"). One made in Hourline points at its place; one found on the platform has none.
/// </summary>
public class SocialPublishedItem
{
    public long Id { get; set; }

    public long AccountId { get; set; }

    /// <summary>The platform's own id of it.</summary>
    public string ExternalId { get; set; } = string.Empty;

    /// <summary>The place of a Hourline post it is; null when it wasn't made in Hourline.</summary>
    public long? TargetId { get; set; }

    public SocialItemFormat Format { get; set; }

    public DateTime PublishedAt { get; set; }

    public string? Permalink { get; set; }

    /// <summary>The start of its text, for one not made in Hourline.</summary>
    public string? Caption { get; set; }

    /// <summary>Hourline's own small copy of its picture in the content store, so a card never depends on the platform's expiring links.</summary>
    public string? ThumbnailKey { get; set; }

    /// <summary>Whether money was ever put behind it.</summary>
    public bool Boosted { get; set; }

    public DateTime CreatedAt { get; set; }
}

/// <summary>
/// How one item that went out was doing on a day, as the platform reported it. The figures are the platform's
/// running totals, read once a day, so a day's row is where the post stood by then. A figure the platform didn't give
/// is null, never zero.
/// </summary>
public class SocialPostMetric
{
    public long Id { get; set; }

    public long ItemId { get; set; }

    /// <summary>The company day the figures were read on.</summary>
    public DateOnly Day { get; set; }

    /// <summary>How many whole days it had been out when read, so posts are compared at the same age.</summary>
    public int? AgeDays { get; set; }

    /// <summary>True on a reading that won't move any more: a backfilled one, or one read at 28 days or later.</summary>
    public bool Settled { get; set; }

    /// <summary>How many different accounts saw it.</summary>
    public long? Reach { get; set; }

    /// <summary>How many times it was shown or played.</summary>
    public long? Views { get; set; }

    public long? Likes { get; set; }

    public long? Comments { get; set; }

    public long? Shares { get; set; }

    public long? Saves { get; set; }

    public long? Reposts { get; set; }

    /// <summary>Visits to the profile that came from it.</summary>
    public long? ProfileVisits { get; set; }

    /// <summary>Follows that came from it.</summary>
    public long? Follows { get; set; }

    public long? LinkClicks { get; set; }

    /// <summary>Every click on it, Facebook's count.</summary>
    public long? Clicks { get; set; }

    /// <summary>A story's replies.</summary>
    public long? Replies { get; set; }

    // how people moved through a story
    public long? NavForward { get; set; }

    public long? NavBack { get; set; }

    public long? NavExit { get; set; }

    public long? NavNext { get; set; }

    /// <summary>A video's average watch time, in milliseconds.</summary>
    public long? WatchMsAvg { get; set; }

    public long? WatchMsTotal { get; set; }

    /// <summary>The share of a reel's plays skipped in its first seconds, as a percentage.</summary>
    public decimal? SkipRate { get; set; }

    public long? Plays { get; set; }

    // the part of the figures that was paid for, where the platform tells it apart
    public long? PaidViews { get; set; }

    public long? PaidLikes { get; set; }

    public long? PaidComments { get; set; }

    public long? ViewsFollowers { get; set; }

    public long? ViewsNonFollowers { get; set; }

    public DateTime FetchedAt { get; set; }
}

/// <summary>How an account stood on a day: its followers, and what the platform reported for that day.</summary>
public class SocialAccountMetric
{
    public long Id { get; set; }

    public long AccountId { get; set; }

    public DateOnly Day { get; set; }

    public long? Followers { get; set; }

    public long? Reach { get; set; }

    public long? Views { get; set; }

    public long? Interactions { get; set; }

    public long? AccountsEngaged { get; set; }

    public long? FollowsGained { get; set; }

    public long? Unfollows { get; set; }

    public long? ProfileLinkTaps { get; set; }

    public long? PageViews { get; set; }

    public long? VideoViews { get; set; }

    /// <summary>The platform's own count of different accounts over 7 and 28 days: a reach is never added up.</summary>
    public long? Reach7d { get; set; }

    public long? Reach28d { get; set; }

    public long? PaidViews { get; set; }

    public DateTime FetchedAt { get; set; }
}

/// <summary>One part of an account's figure of a day, split one way. The keys are the platform's own.</summary>
public class SocialAccountBreakdown
{
    public long Id { get; set; }

    public long AccountId { get; set; }

    public DateOnly Day { get; set; }

    public SocialBreakdownMetric Metric { get; set; }

    public SocialBreakdownDimension Dimension { get; set; }

    public string Key { get; set; } = string.Empty;

    public long Value { get; set; }
}

/// <summary>Who an account's audience was on a day, one part at a time. Kept, since the platforms keep no history of it.</summary>
public class SocialAudienceSnapshot
{
    public long Id { get; set; }

    public long AccountId { get; set; }

    public DateOnly Day { get; set; }

    public SocialAudience Audience { get; set; }

    public SocialAudienceDimension Dimension { get; set; }

    public string Key { get; set; } = string.Empty;

    public long Value { get; set; }
}

/// <summary>How many of an account's followers were online in an hour of a day, in company time.</summary>
public class SocialFollowerHour
{
    public long Id { get; set; }

    public long AccountId { get; set; }

    public DateOnly Day { get; set; }

    public int Hour { get; set; }

    public long Online { get; set; }
}
