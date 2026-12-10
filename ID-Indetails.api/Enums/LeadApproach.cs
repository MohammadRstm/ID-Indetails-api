namespace ID_Indetails.api.Enums;

/// <summary>How a page was found. Stored as snake_case.</summary>
public enum LeadApproach
{
    /// <summary>Approach B: Exa Search on the objective's queries.</summary>
    ExaSearch,

    /// <summary>Approach A: Claude searching the web for the objective.</summary>
    ClaudeSearch,
}
