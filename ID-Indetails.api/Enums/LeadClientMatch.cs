namespace ID_Indetails.api.Enums;

/// <summary>How a lead's organisation matched an existing client, compared inside Hourline only. Stored as snake_case.</summary>
public enum LeadClientMatch
{
    /// <summary>The same name, the same website or email domain, or the same phone number.</summary>
    Existing,

    /// <summary>One name holds every word of the other.</summary>
    Possible,
}
