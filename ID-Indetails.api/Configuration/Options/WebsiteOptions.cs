using System.ComponentModel.DataAnnotations;

namespace ID_Indetails.api.Configuration.Options;

/// <summary>The public website's own address, for what it tells search engines (docs/website.md, "Search engines").</summary>
public sealed class WebsiteOptions
{
    public const string SectionName = "Website";

    /// <summary>
    /// The website's origin, like https://id-indetails.com: canonical addresses, the sitemap and link previews are built
    /// on it, never on the address a request came in on.
    /// </summary>
    [Required, Url]
    public string PublicUrl { get; init; } = string.Empty;

    public string Origin => PublicUrl.TrimEnd('/');
}
