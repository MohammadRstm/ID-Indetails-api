namespace ID_Indetails.api.Enums;

/// <summary>Where a lead's published date came from. Stored as snake_case.</summary>
public enum LeadDateSource
{
    /// <summary>The page states it.</summary>
    Page,

    /// <summary>The search provider estimated it.</summary>
    Estimated,
}
