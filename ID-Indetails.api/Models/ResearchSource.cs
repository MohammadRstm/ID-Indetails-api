namespace ID_Indetails.api.Models;

/// <summary>
/// One site in the source registry: whether research services may read its pages and keep short quotes from them, and
/// why (docs/research.md, "Sources"). A site with no row may be read and quoted.
/// </summary>
public class ResearchSource
{
    public long Id { get; set; }

    /// <summary>The site, lower case and without <c>www.</c>; the rule covers its subdomains too.</summary>
    public string Domain { get; set; } = string.Empty;

    public bool MayRead { get; set; }

    public bool MayQuote { get; set; }

    public string Reason { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
