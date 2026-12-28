using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Response.Permissions;

/// <summary>A user's permissions, and where each comes from.</summary>
public sealed record UserPermissionsResponse
{
    public required long UserId { get; init; }

    /// <summary>The user's current role (it may have just changed automatically).</summary>
    public required string Role { get; init; }

    /// <summary>Home domain; null for super admins.</summary>
    public string? Domain { get; init; }

    /// <summary>A Design employee who also works in Execution: their defaults are an employee's of both.</summary>
    public required bool IsHybrid { get; init; }

    /// <summary>True for super admins: they always hold every permission and cannot be changed.</summary>
    public required bool IsLocked { get; init; }

    /// <summary>True when the user's permissions differ from their role defaults.</summary>
    public required bool IsJoker { get; init; }

    public required IReadOnlyList<string> VisibleDomains { get; init; }

    /// <summary>What the role gives in the user's home domain, and in Execution too for a hybrid.</summary>
    public required IReadOnlyList<string> RoleDefaults { get; init; }

    /// <summary>What the user actually holds: role defaults plus overrides.</summary>
    public required IReadOnlyList<string> Permissions { get; init; }

    public required IReadOnlyList<PermissionOverrideResponse> Overrides { get; init; }

    /// <summary>Set after an update that changed the user's role automatically.</summary>
    public string? PreviousRole { get; init; }

    /// <summary>
    /// Set after an update that made an employee an admin: from this day (the first of this month) their pay is a fixed
    /// monthly salary, so the client asks the caller to confirm it (the pay in force is <c>GET /api/employees/{id}/pay</c>).
    /// </summary>
    public DateOnly? FixedPayFrom { get; init; }
}

public sealed record PermissionOverrideResponse(
    string Code,
    PermissionEffect Effect,
    string? Reason,
    long GrantedById,
    DateTime SetAt);
