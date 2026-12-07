namespace ID_Indetails.api.Models;

/// <summary>
/// How one place of a published post was doing on a day, as the platform reported it. The figures are the platform's
/// running totals, read once a day, so a day's row is where the post stood by then. A figure the platform didn't give
/// is null, never zero.
/// </summary>
public class SocialPostMetric
{
    public long Id { get; set; }

    public long TargetId { get; set; }

    /// <summary>The company day the figures were read on.</summary>
    public DateOnly Day { get; set; }

    /// <summary>How many different accounts saw it.</summary>
    public long? Reach { get; set; }

    /// <summary>How many times it was shown or played.</summary>
    public long? Views { get; set; }

    public long? Likes { get; set; }

    public long? Comments { get; set; }

    public long? Shares { get; set; }

    public long? Saves { get; set; }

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

    public DateTime FetchedAt { get; set; }
}
