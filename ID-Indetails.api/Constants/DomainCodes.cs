namespace ID_Indetails.api.Constants;

/// <summary>
/// The domains a person can belong to. They are not tenants: this is a single-company system, and a domain only decides
/// which division's data a user may see. Super admins belong to no domain and see them all.
/// <list type="bullet">
/// <item>The two businesses, design and execution, have projects, clients and money.</item>
/// <item>Website is a service: its staff (admins only) manage the company's public website and nothing else.</item>
/// <item>Social is a service too: its staff (admins only) plan and publish the company's social media posts.</item>
/// <item>Leads is a service too: Lead Search, which finds business opportunities on the web. Only super admins use it by
/// default, and its permissions are given to anyone else by hand.</item>
/// <item>Talent is a service too: its staff (admins only) post the company's job openings and review who applies.</item>
/// </list>
/// </summary>
public static class DomainCodes
{
    public const string Design = "design";
    public const string Execution = "execution";
    public const string Website = "website";
    public const string Social = "social";
    public const string Leads = "leads";
    public const string Talent = "talent";

    /// <summary>Every domain, in the order they are listed.</summary>
    public static readonly IReadOnlyList<string> All = [Design, Execution, Website, Social, Leads, Talent];

    /// <summary>The domains with projects, clients and money.</summary>
    public static readonly IReadOnlyList<string> Businesses = [Design, Execution];

    /// <summary>The services: no projects, clients or money, and their staff are admins only.</summary>
    public static readonly IReadOnlyList<string> Services = [Website, Social, Leads, Talent];

    public static bool IsBusiness(string? domain) => domain is Design or Execution;

    public static bool IsService(string? domain) => domain is Website or Social or Leads or Talent;
}
