using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Response.Social;

/// <summary>One link to the website, tagged for one platform, organic or paid.</summary>
public sealed record SocialTaggedLinkResponse(SocialPlatform Platform, bool Paid, string Url);

/// <summary>The tagged links to one page. <c>Tag</c> is what the visits are counted under.</summary>
public sealed record SocialTaggedLinksResponse(long? CampaignId, string? CampaignName, string Path, string Tag, IReadOnlyList<SocialTaggedLinkResponse> Links);

/// <summary>
/// One enquiry in the list. <c>Platform</c> is set when it arrived by one of Hourline's tagged links, <c>Source</c> is
/// whatever source its link named, and <c>CampaignId</c> the content campaign its tag names.
/// </summary>
public sealed record SocialEnquiryRowResponse(
    long Id, string Name, string Email, string? Phone, string MessageStart, string? Source, SocialPlatform? Platform, bool Paid,
    long? CampaignId, string? CampaignName, DateTime ReceivedAt, SocialLeadStatus Status, long? ClientId, bool HasNote);

public sealed record SocialEnquiriesResponse(IReadOnlyList<SocialEnquiryRowResponse> Items, int Page, int PageSize, int TotalCount, int NewCount);

/// <summary>One enquiry in full. <c>DeletedOn</c> is the day it is deleted unless it is linked to a client first.</summary>
public sealed record SocialEnquiryResponse(
    long Id, string Name, string Email, string? Phone, string Message, string? Source, SocialPlatform? Platform, bool Paid,
    long? CampaignId, string? CampaignName, DateTime ReceivedAt, SocialLeadStatus Status, string? Note, string? HandledBy,
    DateTime? HandledAt, long? ClientId, DateOnly? DeletedOn);

/// <summary>One tagged link's way from a post to a client. Each step is counted its own way: never divide one by another.</summary>
/// <param name="CampaignId">Null for the bio link, and for the total.</param>
/// <param name="PostReach">The reach of its posts added up, so someone who saw two of them counts twice; null when none was read.</param>
/// <param name="Sessions">Website visits by its links, as Google Analytics counts them (a floor: only visitors who accepted analytics). Null when the visits were never read.</param>
/// <param name="ContactSends">How often the contact form was sent in those visits, by Google's count.</param>
/// <param name="Enquiries">Messages Hourline kept that arrived by its links.</param>
/// <param name="Clients">The clients those enquiries became.</param>
/// <param name="AgreedRevenue">The agreed revenue, in USD net of TVA, of every project of those clients the caller can see, whenever agreed; null without financial:view.</param>
public sealed record SocialOutcomeLineResponse(
    long? CampaignId, string? Name, bool BioLink, int PostsOut, long? PostReach, int? Sessions, int? Visitors, int? ContactSends,
    int Enquiries, int Clients, decimal? AgreedRevenue);

/// <summary>What social media led to over a span: a line per campaign with a tagged link, the bio link, and the total.</summary>
/// <param name="VisitsReadAt">When the website visits were last read from Google Analytics; null when they never were.</param>
/// <param name="SeesRevenue">Whether the caller holds financial:view, so the revenue is given.</param>
/// <param name="UntracedEnquiries">Enquiries of the span whose link Hourline didn't tag. Not known, never "not from social media".</param>
public sealed record SocialOutcomesResponse(
    DateOnly From, DateOnly To, DateTime? VisitsReadAt, bool SeesRevenue,
    IReadOnlyList<SocialOutcomeLineResponse> Lines, SocialOutcomeLineResponse Total, int UntracedEnquiries, int UntracedClients);
