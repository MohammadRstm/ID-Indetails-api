using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;

namespace ID_Indetails.api.Services.Social.Abstraction;

/// <summary>The tagged links to the company's website (docs/social-media.md, "Business outcomes").</summary>
public interface ISocialLinksService
{
    /// <summary>The links to one page of the website for a campaign, or for the bio with no campaign: one per platform, organic and paid.</summary>
    Task<SocialTaggedLinksResponse> TaggedAsync(SocialTaggedLinksQuery query, CancellationToken cancellationToken = default);
}

/// <summary>What social media led to: posts, website visits, enquiries, clients and their agreed revenue, per tagged link.</summary>
public interface ISocialOutcomesService
{
    /// <summary>The funnel of a span (the last 30 days by default). The revenue is given only to holders of financial:view.</summary>
    Task<SocialOutcomesResponse> GetAsync(SocialAnalyticsQuery query, CancellationToken cancellationToken = default);
}

/// <summary>Reads from Google Analytics the visits Hourline's tagged links brought, and keeps them by day.</summary>
public interface ISocialLinkVisitsReader
{
    /// <summary>Reads the last days again and returns how many rows are kept for them. Google failing throws.</summary>
    Task<int> ReadAsync(CancellationToken cancellationToken = default);
}
