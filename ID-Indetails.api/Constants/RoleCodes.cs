namespace ID_Indetails.api.Constants;

/// <summary>
/// Access levels. The strings must match the React client's <c>config/roles.ts</c>.
/// </summary>
public static class RoleCodes
{
    public const string SuperAdmin = "super_admin";
    public const string Admin = "admin";
    public const string Employee = "employee";

    /// <summary>
    /// Support staff (cleaners, drivers, guards): paid a fixed salary, with advances and time off, but with no account.
    /// They never sign in, hold no permission, belong to no business and are never invited; only super admins see them.
    /// </summary>
    public const string Staff = "staff";

    /// <summary>The roles someone can be invited to or given: every role with an account.</summary>
    public static readonly IReadOnlyList<string> All = [SuperAdmin, Admin, Employee];

    /// <summary>Every role a paid person can have, support staff included (salary filters).</summary>
    public static readonly IReadOnlyList<string> Paid = [SuperAdmin, Admin, Employee, Staff];
}
