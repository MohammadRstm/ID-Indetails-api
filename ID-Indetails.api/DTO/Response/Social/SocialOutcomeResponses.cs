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
