namespace ID_Indetails.api.DTO.Request.WorkEntries;

/// <summary>Parts of one person's logs, all of one company day. Times are UTC instants in whole minutes.</summary>
public record RefusalPreviewRequest
{
    public long UserId { get; init; }

    public IReadOnlyList<RefusedLogRequest> Logs { get; init; } = [];
}

public sealed record RefuseHoursRequest : RefusalPreviewRequest
{
    /// <summary>Why, shown to the person.</summary>
    public string Reason { get; init; } = string.Empty;

    /// <summary>Whether the person may log the refused time again. It can also be opened later.</summary>
    public bool AllowRelog { get; init; }
}

public sealed record RefusedLogRequest
{
    public long EntryId { get; init; }

    /// <summary>The log's times as the caller sees them: a log changed since is refused (<c>hours_changed</c>).</summary>
    public DateTime StartedAt { get; init; }

    public DateTime EndedAt { get; init; }

    /// <summary>What to refuse of it: one part covering it all refuses the whole log.</summary>
    public IReadOnlyList<RefusedPartRequest> Parts { get; init; } = [];
}

public sealed record RefusedPartRequest
{
    public DateTime StartedAt { get; init; }

    public DateTime EndedAt { get; init; }
}

public sealed record OpenRefusedDayRequest
{
    public long UserId { get; init; }

    /// <summary>The company day.</summary>
    public DateOnly Day { get; init; }
}

/// <summary>Days are company-time-zone days, both inclusive.</summary>
public sealed record RefusalListQuery
{
    /// <summary>Whose refused hours; everyone's when left out. Without <c>work_entry:view_all</c> it is always the caller's own.</summary>
    public long? UserId { get; init; }

    public DateOnly From { get; init; }

    public DateOnly To { get; init; }
}
