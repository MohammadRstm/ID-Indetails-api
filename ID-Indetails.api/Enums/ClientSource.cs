namespace ID_Indetails.api.Enums;

/// <summary>How a client found the company. Stored as snake_case.</summary>
public enum ClientSource
{
    Referral,
    Instagram,
    Facebook,
    Website,
    /// <summary>They filled in one of the company's Meta lead forms.</summary>
    LeadAd,
    WalkIn,
    Other,
}
