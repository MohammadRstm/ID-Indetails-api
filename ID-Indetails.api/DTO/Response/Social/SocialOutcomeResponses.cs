using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Response.Social;

/// <summary>One link to the website, tagged for one platform, organic or paid.</summary>
public sealed record SocialTaggedLinkResponse(SocialPlatform Platform, bool Paid, string Url);

/// <summary>The tagged links to one page. <c>Tag</c> is what the visits are counted under.</summary>
public sealed record SocialTaggedLinksResponse(long? CampaignId, string? CampaignName, string Path, string Tag, IReadOnlyList<SocialTaggedLinkResponse> Links);
