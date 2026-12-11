namespace ID_Indetails.api.DTO.Request.Social;

public sealed record SocialTaggedLinksQuery
{
    /// <summary>The content campaign the link belongs to. Leave out for the link in the bio.</summary>
    public long? CampaignId { get; init; }

    /// <summary>The page of the website, as a path (<c>/projects/villa-x</c>). Leave out for the home page.</summary>
    public string? Path { get; init; }
}

public sealed record SocialEnquiriesQuery
{
    public ID_Indetails.api.Enums.SocialLeadStatus? Status { get; init; }

    /// <summary>Words in an enquiry's name, email, phone or message.</summary>
    public string? Search { get; init; }

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 30;
}

/// <summary>How an enquiry was handled: its status, a note, and the client it became.</summary>
public sealed record UpdateSocialEnquiryRequest
{
    public ID_Indetails.api.Enums.SocialLeadStatus Status { get; init; }

    public string? Note { get; init; }

    /// <summary>Set with <c>became_client</c>: the client made from the enquiry.</summary>
    public long? ClientId { get; init; }
}
