using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.Payroll.Abstraction;

/// <summary>What salaries are calculated from, loaded for everyone at once (one query per source).</summary>
public interface IPayrollRepository
{
    /// <summary>
    /// People employed at some point since <paramref name="employedSince"/> (a period of employment still going or
    /// ended since then), in the given domains (super admins only when asked), with their team and periods.
    /// </summary>
    Task<IReadOnlyList<User>> PeopleAsync(
        IReadOnlyList<string> domains,
        bool includeSuperAdmins,
        string? domain,
        string? search,
        DateOnly employedSince,
        CancellationToken cancellationToken = default);

    /// <summary>The active pay rows (superseded ones are filtered out).</summary>
    Task<IReadOnlyList<UserPayHistory>> PayHistoryAsync(IReadOnlyCollection<long> userIds, CancellationToken cancellationToken = default);

    /// <summary>The projects someone logged live work on from <paramref name="fromUtc"/>, not tracked: what a change of their pay re-prices.</summary>
    Task<IReadOnlyList<Project>> ProjectsWorkedOnAsync(long userId, DateTime fromUtc, CancellationToken cancellationToken = default);

    /// <summary>Each person's role and business today.</summary>
    Task<IReadOnlyDictionary<long, RoleRow>> RolesAsync(IReadOnlyCollection<long> userIds, CancellationToken cancellationToken = default);

    /// <summary>Every recorded role change of the people, manual or automatic, and every move to the other business, oldest first.</summary>
    Task<IReadOnlyList<RoleChangeRow>> RoleChangesAsync(IReadOnlyCollection<long> userIds, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WorkEntryTime>> WorkAsync(
        IReadOnlyCollection<long> userIds,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken = default);

    /// <summary>Live excuses of these months, with their days.</summary>
    Task<IReadOnlyList<HourExcuse>> ExcusesAsync(
        IReadOnlyCollection<long> userIds,
        IReadOnlyCollection<DateOnly> months,
        CancellationToken cancellationToken = default);

    /// <summary>Work on these projects started in the window.</summary>
    Task<IReadOnlyList<WorkEntryTime>> WorkOnProjectsAsync(
        IReadOnlyCollection<long> projectIds,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken = default);

    /// <summary>These people with their team, not tracked, whatever their status.</summary>
    Task<IReadOnlyList<User>> UsersAsync(IReadOnlyCollection<long> userIds, CancellationToken cancellationToken = default);

    /// <summary>A domain's projects, newest first, with their client's name.</summary>
    Task<IReadOnlyList<ProjectLabel>> ProjectsAsync(IReadOnlyList<string> businesses, CancellationToken cancellationToken = default);

    /// <summary>The icon and tint of these projects, by id.</summary>
    Task<IReadOnlyDictionary<long, ProjectLook>> ProjectLooksAsync(IReadOnlyCollection<long> projectIds, CancellationToken cancellationToken = default);
}

/// <param name="TimeOffOvertime">Hours on a day of time off approved as overtime: all of them are overtime.</param>
public sealed record WorkEntryTime(long Id, long UserId, long ProjectId, DateTime StartedAt, int Minutes, bool TimeOffOvertime = false);

public sealed record RoleRow(string Role, string? Domain);

/// <param name="IsMove">A move from one business to the other rather than a role change: <paramref name="From"/> and <paramref name="To"/> are businesses.</param>
public sealed record RoleChangeRow(long UserId, DateTime OccurredAt, string From, string To, bool IsMove);

public sealed record ProjectLabel(long Id, string Title, string? ClientName, string? ClientOrganisation, string Code, string Domain);

public sealed record ProjectLook(string? Icon, string? Tint);
