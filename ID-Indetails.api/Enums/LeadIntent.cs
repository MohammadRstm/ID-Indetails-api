namespace ID_Indetails.api.Enums;

/// <summary>How plainly a page asks for the company's services. Stored as snake_case.</summary>
public enum LeadIntent
{
    /// <summary>Someone asks for a service the company offers.</summary>
    Explicit,

    /// <summary>A project or plan that will need the company's services.</summary>
    Indirect,

    /// <summary>A possible client, with no project or request on the page.</summary>
    Prospect,

    None,
}
