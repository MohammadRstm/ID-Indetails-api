using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Request.TimeOff;

/// <summary>An employee asking for whole days off.</summary>
public sealed record AskTimeOffRequest
{
    public DateOnly FirstDay { get; init; }

    public DateOnly LastDay { get; init; }

    /// <summary>Why: required, and seen only by the super admins.</summary>
    public string Reason { get; init; } = string.Empty;
}

/// <summary>Time off a super admin records for a support staff member: it counts at once.</summary>
public sealed record RecordStaffTimeOffRequest
{
    public long UserId { get; init; }

    public DateOnly FirstDay { get; init; }

    public DateOnly LastDay { get; init; }

    /// <summary>Unpaid days come off the month's salary; paid ones change nothing.</summary>
    public bool IsPaid { get; init; }

    public string? Note { get; init; }
}

public sealed record ApproveTimeOffRequest
{
    /// <summary>Whether the days off are paid.</summary>
    public bool IsPaid { get; init; }

    public string? Note { get; init; }
}

/// <summary>Declining a request, or rejecting approved time off: the note is optional.</summary>
public sealed record TimeOffNoteRequest
{
    public string? Note { get; init; }
}

/// <summary>A super admin correcting approved time off: the new days and pay, and why.</summary>
public sealed record ChangeTimeOffRequest
{
    public DateOnly FirstDay { get; init; }

    public DateOnly LastDay { get; init; }

    public bool IsPaid { get; init; }

    /// <summary>Why it changed: required, kept in the activity feed and told to the employee.</summary>
    public string Reason { get; init; } = string.Empty;
}

public sealed record TimeOffListQuery
{
    public TimeOffView View { get; init; } = TimeOffView.Pending;

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 25;
}

/// <summary>Who is off on any day from <see cref="From"/> to <see cref="To"/>; today when both are left out.</summary>
public sealed record AwayQuery
{
    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }
}
