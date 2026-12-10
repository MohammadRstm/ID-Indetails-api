namespace ID_Indetails.api.Enums;

/// <summary>What the check concluded about a page (docs/lead-search.md, "Labels"). Stored as snake_case.</summary>
public enum LeadLabel
{
    /// <summary>Someone asks for a service the company offers, in one of its markets, and it is still open.</summary>
    QualifiedExplicit,

    /// <summary>A project or plan that will need the company's services, early enough to act on.</summary>
    QualifiedIndirect,

    /// <summary>A possible client with no current project or request, or a lead without a quote to show it.</summary>
    ProspectOnly,

    /// <summary>The deadline has passed, or the project is too far along to join.</summary>
    Expired,

    /// <summary>Wrong service, wrong market, or the wrong kind of page.</summary>
    Irrelevant,

    /// <summary>The page couldn't be read.</summary>
    Unverifiable,

    /// <summary>The page doesn't show what the search provider said it did.</summary>
    Fabricated,
}
