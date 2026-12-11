namespace ID_Indetails.api.DTO.Request.Social;

public sealed record SocialTaggedLinksQuery
{
    /// <summary>The content campaign the link belongs to. Leave out for the link in the bio.</summary>
    public long? CampaignId { get; init; }

    /// <summary>The page of the website, as a path (<c>/projects/villa-x</c>). Leave out for the home page.</summary>
    public string? Path { get; init; }
}
