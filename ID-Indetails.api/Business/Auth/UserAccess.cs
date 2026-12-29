using ID_Indetails.api.Constants;

namespace ID_Indetails.api.Business.Auth;

/// <summary>
/// What a user may do right now: their effective permissions and the domains whose data they
/// may see. Built by <see cref="EffectivePermissions.Resolve"/>; endpoints only ever ask for
/// permissions, never for a role.
/// </summary>
/// <param name="IsJoker">True when an admin or employee holds a different set from their role defaults.</param>
/// <param name="VisibleDomains">
/// Their home domain, plus any other domain once they hold one of its permissions. Super
/// admins see them all.
/// </param>
public sealed record UserAccess(
    long UserId,
    string Role,
    string? Domain,
    IReadOnlyList<string> Permissions,
    bool IsJoker,
    IReadOnlyList<string> VisibleDomains)
{
    /// <summary>A Design employee who also works in Execution: <see cref="Domain"/> stays Design.</summary>
    public bool IsHybrid { get; init; }

    /// <summary>Set while a super admin has ended their sessions: no token of theirs is accepted.</summary>
    public DateTime? SessionsRevokedAt { get; init; }

    /// <summary>Tokens issued before this are refused for good.</summary>
    public DateTime? SessionsValidFrom { get; init; }

    public bool IsSuperAdmin => Role == RoleCodes.SuperAdmin;

    public bool Has(string permission) => Permissions.Contains(permission);

    /// <summary>
    /// Whether records of <paramref name="domain"/> are visible. Company-level records
    /// (<c>null</c>) are visible to everyone; what they may do with them is up to permissions.
    /// </summary>
    public bool CanSee(string? domain) => domain is null || VisibleDomains.Contains(domain);

    /// <summary>The businesses (design, execution) among <see cref="VisibleDomains"/>: where their projects, clients and money are.</summary>
    public IReadOnlyList<string> VisibleBusinesses => VisibleDomains.Where(DomainCodes.IsBusiness).ToList();

    /// <summary>They see both businesses (super admins always do).</summary>
    public bool SeesEveryBusiness => DomainCodes.Businesses.All(VisibleDomains.Contains);

    /// <summary>
    /// Whether they may see the hours other people logged on projects of <paramref name="business"/>: a site's need a
    /// permission of their own, so whoever sees everyone's Design hours doesn't see a site's with them.
    /// </summary>
    public bool SeesHoursOf(string business)
        => CanSee(business) && Has(business == DomainCodes.Execution ? PermissionCodes.SiteHoursView : PermissionCodes.WorkEntryViewAll);

    /// <summary>
    /// Whether a report they may open can name projects of <paramref name="business"/> beside someone's hours or their
    /// cost. The report's own permission covers Design's; a site's need the one for sites' hours.
    /// </summary>
    public bool NamesWorkOn(string business)
        => CanSee(business) && (business != DomainCodes.Execution || Has(PermissionCodes.SiteHoursView));

    /// <summary>A deactivated or missing account: nothing at all.</summary>
    public static UserAccess None(long userId, string role, string? domain) => new(userId, role, domain, [], false, []);
}
