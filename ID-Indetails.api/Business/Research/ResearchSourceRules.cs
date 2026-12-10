namespace ID_Indetails.api.Business.Research;

/// <summary>
/// The source registry (docs/research.md, "Sources"): one rule per site, saying whether its pages may be read and whether
/// short quotes from them may be kept. A rule covers the site and its subdomains, and the most specific rule wins. A site
/// with no rule may be read and quoted.
/// </summary>
public static class ResearchSourceRules
{
    public const int MaxDomainLength = 253;
    public const int MaxReasonLength = 300;

    public sealed record Rule(string Domain, bool MayRead, bool MayQuote);

    public static Rule? Find(string url, IEnumerable<Rule> rules)
    {
        var host = ResearchUrls.Host(url);
        return rules
            .Where(r => ResearchUrls.IsOnSite(host, r.Domain))
            .MaxBy(r => r.Domain.Length);
    }

    public static bool MayRead(string url, IEnumerable<Rule> rules) => Find(url, rules)?.MayRead ?? true;

    public static bool MayQuote(string url, IEnumerable<Rule> rules) => Find(url, rules) is not { } rule || rule is { MayRead: true, MayQuote: true };
}
