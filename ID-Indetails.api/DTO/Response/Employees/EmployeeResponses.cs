using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Response.Employees;

/// <summary>A row of the people list.</summary>
public record EmployeeSummaryResponse
{
    public required long Id { get; init; }

    public required string Email { get; init; }

    /// <summary>Empty until an invited person signs up.</summary>
    public string? FirstName { get; init; }

    public string? LastName { get; init; }

    public required string Role { get; init; }

    /// <summary>Their home; null for super admins.</summary>
    public string? Domain { get; init; }

    /// <summary>A Design employee who also works in Execution.</summary>
    public bool IsHybrid { get; init; }

    public TeamSummaryResponse? Team { get; init; }

    public string? Position { get; init; }

    /// <summary>Their profile photo, read through <c>GET /api/files/{id}</c>.</summary>
    public long? PhotoFileId { get; init; }

    public required UserStatus Status { get; init; }

    /// <summary>True when their permissions differ from their role defaults.</summary>
    public required bool IsJoker { get; init; }

    public DateOnly? JoinedOn { get; init; }

    /// <summary>The last working day of someone who left; null while they work here.</summary>
    public DateOnly? LeftOn { get; init; }

    public DateTime? LastSeenAt { get; init; }

    /// <summary>Whether they have the live connection open now.</summary>
    public bool Online { get; init; }

    /// <summary>When a super admin ended their sessions; they can't sign in until it is restored. Null otherwise.</summary>
    public DateTime? SessionsRevokedAt { get; init; }
}

/// <summary>A person's profile.</summary>
public sealed record EmployeeResponse : EmployeeSummaryResponse
{
    public string? Phone { get; init; }

    public required DateTime CreatedAt { get; init; }

    /// <summary>The pay in force today. Only for callers who may see financials or manage pay.</summary>
    public PayResponse? CurrentPay { get; init; }

    /// <summary>
    /// Set after a role change that made an employee an admin or super admin: from this day (the first of this month)
    /// their pay is a fixed monthly salary, so the client asks the caller to confirm it, starting from <see cref="CurrentPay"/>.
    /// </summary>
    public DateOnly? FixedPayFrom { get; init; }
}

/// <summary>One dated pay change.</summary>
/// <param name="Amount">The monthly salary.</param>
/// <param name="OvertimeRate">What an hour of overtime is paid at, before the multiplier: the one set with the salary.</param>
/// <param name="SupersededAt">When a later change dated on or before this one replaced it; null while it is active.</param>
/// <param name="SupersededById">Who made that change.</param>
public sealed record PayResponse(
    long Id,
    DateOnly EffectiveFrom,
    decimal Amount,
    string Currency,
    decimal OvertimeRate,
    string? Note,
    DateTime CreatedAt,
    long? CreatedById,
    DateTime? SupersededAt = null,
    long? SupersededById = null);

/// <summary>
/// What a pay change would do, worked out by making it and rolling it back: the figures are exactly what it lands.
/// </summary>
/// <param name="Replaces">The active entries from its day onward that it replaces.</param>
/// <param name="Months">Each month from its day's month to this one.</param>
/// <param name="Projects">The projects whose labour it moves, worst profit first; only for callers who see their money.</param>
public sealed record PayPreviewResponse(
    DateOnly EffectiveFrom,
    IReadOnlyList<PayResponse> Replaces,
    IReadOnlyList<PayPreviewMonthResponse> Months,
    IReadOnlyList<PayPreviewProjectResponse> Projects);

/// <summary>A month as Salaries works it out, before and after: null where no pay covers it.</summary>
/// <param name="AdvanceBefore">What salary advances take from the month's pay, in <paramref name="AdvanceCurrency"/>.</param>
/// <param name="AdvanceCurrency">The advances' currency; null when the person has none.</param>
public sealed record PayPreviewMonthResponse(
    DateOnly Month,
    decimal? SalaryBefore,
    string? CurrencyBefore,
    decimal? SalaryAfter,
    string? CurrencyAfter,
    decimal AdvanceBefore,
    decimal AdvanceAfter,
    string? AdvanceCurrency);

/// <summary>A project's labour and profit before and after, in USD.</summary>
/// <param name="ReachesZero">A running client project held to the profit floor whose profit drops to zero or below.</param>
public sealed record PayPreviewProjectResponse(
    long ProjectId,
    string Title,
    decimal LabourBefore,
    decimal LabourAfter,
    decimal ProfitBefore,
    decimal ProfitAfter,
    bool ReachesZero);
