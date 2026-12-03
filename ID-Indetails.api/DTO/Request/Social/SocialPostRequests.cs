using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Request.Social;

/// <summary>A post, whole each time: its text, its pictures in order and where it goes.</summary>
public sealed record SocialPostRequest
{
    public string Caption { get; init; } = string.Empty;

    /// <summary>What kind of content it is; free text, up to 40 characters.</summary>
    public string? Pillar { get; init; }

    public IReadOnlyList<SocialPostMediaRequest> Media { get; init; } = [];

    public IReadOnlyList<SocialPostTargetRequest> Targets { get; init; } = [];
}

public sealed record SocialPostMediaRequest
{
    public long AssetId { get; init; }

    /// <summary>What the picture shows, for people who can't see it.</summary>
    public string? AltText { get; init; }
}

public sealed record SocialPostTargetRequest
{
    public long AccountId { get; init; }

    public SocialPlacement Placement { get; init; }

    /// <summary>This place's own text; empty takes the post's.</summary>
    public string? Caption { get; init; }
}

/// <summary>The posts list: a page, most recently changed first. The days bound when a post goes or went out (company time).</summary>
public sealed record SocialPostsQuery
{
    public SocialPostStatus? Status { get; init; }

    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 30;
}

/// <summary>Says what became of a target nobody could tell had gone out.</summary>
public sealed record ResolveSocialTargetRequest
{
    /// <summary>True when it is on the platform; false when it isn't, so it can be sent again.</summary>
    public bool Published { get; init; }
}

/// <summary>Sends a post for approval, with the time its writer would like it to go out, if any.</summary>
public sealed record SubmitSocialPostRequest
{
    /// <summary>The time asked for; null leaves it to whoever approves.</summary>
    public DateTime? ScheduledAt { get; init; }
}

/// <summary>Sets a post to go out at a time.</summary>
public sealed record ScheduleSocialPostRequest
{
    public DateTime ScheduledAt { get; init; }
}

/// <summary>Sends a post that waits for approval back to drafts.</summary>
public sealed record ReturnSocialPostRequest
{
    /// <summary>What to change, for whoever wrote it. Up to 500 characters.</summary>
    public string? Note { get; init; }
}

/// <summary>The calendar: every post that goes or went out from one day to another (company time), both included.</summary>
public sealed record SocialCalendarQuery
{
    public DateOnly From { get; init; }

    public DateOnly To { get; init; }
}
