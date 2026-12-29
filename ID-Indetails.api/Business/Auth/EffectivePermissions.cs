using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Auth;

/// <summary>
/// Works out what a user holds, in this order:
/// <list type="number">
/// <item>Super admins hold every permission. Overrides never apply to them.</item>
/// <item>Everyone else starts from their role's defaults in their home domain (permissions
/// limited to the other domain are left out),</item>
/// <item>then gains their <see cref="PermissionEffect.Grant"/> overrides and loses their
/// <see cref="PermissionEffect.Revoke"/> overrides.</item>
/// </list>
/// Only employees log hours: admins and super admins never hold <see cref="PermissionCatalog.OwnWork"/>, whatever the
/// overrides say. A hybrid (a Design employee who also works in Execution) starts from an employee's defaults of both
/// businesses and sees both. Holding a permission of another domain opens that domain's data to the user. Someone whose home is a
/// service (the website, social media) holds only that service's permissions by default, and the few others
/// <see cref="PermissionCatalog.ServiceStaffHold"/> names (Proton, for social media's staff). Support staff hold nothing.
/// </summary>
public static class EffectivePermissions
{
    /// <param name="DomainCode">The domain the permission is limited to; null for either domain.</param>
    public sealed record Grant(string Code, string? DomainCode);

    public sealed record Override(string Code, PermissionEffect Effect);

    /// <summary>The role's default permissions for someone whose home domain is <paramref name="userDomain"/>.</summary>
    /// <param name="isHybrid">They also work in Execution. Only employees do: another role's defaults ignore it.</param>
    public static IReadOnlySet<string> RoleDefaults(string roleCode, string? userDomain, IEnumerable<Grant> roleGrants, bool isHybrid = false)
    {
        var alsoInExecution = isHybrid && roleCode == RoleCodes.Employee;
        var applicable = roleCode == RoleCodes.SuperAdmin
            ? roleGrants
            : roleGrants.Where(g => g.DomainCode == userDomain
                || (alsoInExecution && g.DomainCode == DomainCodes.Execution)
                || (g.DomainCode is null && (DomainCodes.IsBusiness(userDomain) || PermissionCatalog.ServiceStaffHold(roleCode, userDomain, g.Code))));

        return applicable
            .Select(g => g.Code)
            .Where(code => roleCode == RoleCodes.Employee || !PermissionCatalog.OwnWork.Contains(code))
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Whether an override still changes something for someone with these defaults: when the defaults change, one that
    /// says what they already say is dropped.
    /// </summary>
    public static bool Differs(Override o, IReadOnlySet<string> defaults)
        => defaults.Contains(o.Code) == (o.Effect == PermissionEffect.Revoke);

    /// <summary>Role defaults with the overrides applied. Overrides for unknown permissions are ignored.</summary>
    public static IReadOnlySet<string> Apply(
        IReadOnlySet<string> defaults,
        IEnumerable<Override> overrides,
        IReadOnlyCollection<Grant> catalog)
    {
        var known = catalog.Select(p => p.Code).ToHashSet(StringComparer.Ordinal);
        var effective = new HashSet<string>(defaults, StringComparer.Ordinal);

        foreach (var o in overrides.Where(o => known.Contains(o.Code)))
        {
            if (o.Effect == PermissionEffect.Grant)
            {
                effective.Add(o.Code);
            }
            else
            {
                effective.Remove(o.Code);
            }
        }

        return effective;
    }

    /// <param name="catalog">Every permission that exists, with the domain it is limited to.</param>
    /// <param name="roleGrants">The grants of <paramref name="roleCode"/>.</param>
    public static UserAccess Resolve(
        long userId,
        string roleCode,
        string? userDomain,
        IReadOnlyCollection<Grant> catalog,
        IEnumerable<Grant> roleGrants,
        IEnumerable<Override> overrides,
        bool isHybrid = false)
    {
        // support staff have no account: nothing, whatever an override says
        if (roleCode == RoleCodes.Staff)
        {
            return new UserAccess(userId, roleCode, userDomain, [], IsJoker: false, []);
        }

        if (roleCode == RoleCodes.SuperAdmin)
        {
            return new UserAccess(
                userId, roleCode, userDomain, Sorted(catalog.Select(p => p.Code).Except(PermissionCatalog.OwnWork)), IsJoker: false, DomainCodes.All);
        }

        var defaults = RoleDefaults(roleCode, userDomain, roleGrants, isHybrid);
        var effective = Apply(defaults, overrides, catalog);
        if (roleCode != RoleCodes.Employee)
        {
            effective = effective.Except(PermissionCatalog.OwnWork).ToHashSet(StringComparer.Ordinal);
        }

        return new UserAccess(
            userId,
            roleCode,
            userDomain,
            Sorted(effective),
            IsJoker: !effective.SetEquals(defaults),
            VisibleDomains(userDomain, effective, catalog, isHybrid))
        {
            IsHybrid = isHybrid,
        };
    }

    /// <summary>The home domain (and Execution for a hybrid), plus every domain the user holds a domain-limited permission of.</summary>
    public static IReadOnlyList<string> VisibleDomains(
        string? userDomain,
        IReadOnlySet<string> effective,
        IEnumerable<Grant> catalog,
        bool isHybrid = false)
    {
        var domains = catalog
            .Where(p => p.DomainCode is not null && effective.Contains(p.Code))
            .Select(p => p.DomainCode!)
            .Append(userDomain)
            .Append(isHybrid ? DomainCodes.Execution : null)
            .OfType<string>()
            .ToHashSet();

        return DomainCodes.All.Where(domains.Contains).ToList();
    }

    private static IReadOnlyList<string> Sorted(IEnumerable<string> codes)
        => codes.Distinct().Order(StringComparer.Ordinal).ToList();
}
