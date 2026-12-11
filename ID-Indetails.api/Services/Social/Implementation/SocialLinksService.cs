using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Social.Implementation;

public sealed class SocialLinksService(ISocialCampaignRepository campaigns, IOptions<WebsiteOptions> website) : ISocialLinksService
{
    public async Task<SocialTaggedLinksResponse> TaggedAsync(SocialTaggedLinksQuery query, CancellationToken cancellationToken = default)
    {
        string? name = null;
        if (query.CampaignId is { } id)
        {
            name = (await campaigns.GetAsync(id, cancellationToken: cancellationToken) ?? throw new NotFoundException("That campaign doesn't exist.")).Name;
        }

        var path = string.IsNullOrEmpty(query.Path) ? "/" : query.Path;
        var links = Enum.GetValues<SocialPlatform>()
            .SelectMany(platform => new[] { false, true }.Select(paid => new SocialTaggedLinkResponse(
                platform, paid, SocialLinkRules.Url(website.Value.Origin, path, platform, paid, query.CampaignId))))
            .ToList();
        return new SocialTaggedLinksResponse(query.CampaignId, name, path, SocialLinkRules.CampaignTag(query.CampaignId), links);
    }
}
