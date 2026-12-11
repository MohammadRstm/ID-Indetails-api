using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Clients.Abstraction;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Email.Implementation;
using ID_Indetails.api.Services.Social.Abstraction;

namespace ID_Indetails.api.Services.Social.Implementation;

public sealed class SocialEnquiriesService(
    ISocialOutcomesRepository outcomes,
    IClientRepository clients,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork,
    IClock clock) : ISocialEnquiriesService
{
    private const string NotFound = "That enquiry doesn't exist.";

    public async Task KeepAsync(WebsiteContactMessage message, string? source, string? medium, string? campaign, CancellationToken cancellationToken = default)
    {
        outcomes.AddEnquiry(new WebsiteEnquiry
        {
            Name = message.Name,
            Email = message.Email,
            Phone = message.Phone,
            Message = message.Message,
            Source = SocialEnquiryRules.Tag(source, SocialEnquiryRules.MaxSourceLength),
            Medium = SocialEnquiryRules.Tag(medium, SocialEnquiryRules.MaxSourceLength),
            Campaign = SocialEnquiryRules.Tag(campaign, SocialEnquiryRules.MaxCampaignLength),
            ReceivedAt = message.SentAtUtc,
            Status = SocialLeadStatus.New,
        });
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<SocialEnquiriesResponse> ListAsync(SocialEnquiriesQuery query, CancellationToken cancellationToken = default)
    {
        var (enquiries, total) = await outcomes.ListEnquiriesAsync(
            new WebsiteEnquiryFilter(query.Status, query.Search, (query.Page - 1) * query.PageSize, query.PageSize), cancellationToken);
        var names = await NamesAsync(enquiries, cancellationToken);
        return new SocialEnquiriesResponse(
            enquiries.Select(e =>
            {
                var campaignId = SocialLinkRules.CampaignOf(e.Campaign);
                return new SocialEnquiryRowResponse(
                    e.Id, e.Name, e.Email, e.Phone, SocialEnquiryRules.Start(e.Message), e.Source, Platform(e), Paid(e), campaignId,
                    campaignId is { } id ? names.GetValueOrDefault(id) : null, e.ReceivedAt, e.Status, e.ClientId, !string.IsNullOrEmpty(e.Note));
            }).ToList(),
            query.Page,
            query.PageSize,
            total,
            await outcomes.NewEnquiriesAsync(cancellationToken));
    }

    public async Task<SocialEnquiryResponse> GetAsync(long id, CancellationToken cancellationToken = default)
        => await ResponseAsync(await outcomes.GetEnquiryAsync(id, cancellationToken: cancellationToken) ?? throw new NotFoundException(NotFound), cancellationToken);

    public async Task<SocialEnquiryResponse> UpdateAsync(long id, UpdateSocialEnquiryRequest request, CancellationToken cancellationToken = default)
    {
        var enquiry = await outcomes.GetEnquiryAsync(id, forUpdate: true, cancellationToken) ?? throw new NotFoundException(NotFound);
        if (request.ClientId is { } clientId && !await outcomes.ClientExistsAsync(clientId, cancellationToken))
        {
            throw new RequestValidationException(ErrorCodes.ValidationFailed, "clientId", "That client doesn't exist.");
        }

        enquiry.Status = request.Status;
        enquiry.Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        enquiry.ClientId = request.Status == SocialLeadStatus.BecameClient ? request.ClientId : null;
        enquiry.HandledById = currentUser.Id;
        enquiry.HandledAt = clock.UtcNow;
        // the client it became found the company where the enquiry's link says, unless someone already said how
        if (enquiry.ClientId is { } becameClient && await clients.GetForUpdateAsync(becameClient, cancellationToken) is { Source: null } client)
        {
            client.Source = SocialEnquiryRules.SourceOf(enquiry.Source);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await ResponseAsync(enquiry, cancellationToken);
    }

    public Task<int> DeleteExpiredAsync(CancellationToken cancellationToken = default)
        => outcomes.DeleteEnquiriesAsync(SocialEnquiryRules.DeleteBefore(clock.UtcNow), cancellationToken);

    private async Task<SocialEnquiryResponse> ResponseAsync(WebsiteEnquiry e, CancellationToken cancellationToken)
    {
        var campaignId = SocialLinkRules.CampaignOf(e.Campaign);
        var names = await NamesAsync([e], cancellationToken);
        return new SocialEnquiryResponse(
            e.Id, e.Name, e.Email, e.Phone, e.Message, e.Source, Platform(e), Paid(e), campaignId,
            campaignId is { } id ? names.GetValueOrDefault(id) : null, e.ReceivedAt, e.Status, e.Note,
            e.HandledById is { } by ? await outcomes.PersonNameAsync(by, cancellationToken) : null,
            e.HandledAt,
            e.ClientId,
            e.ClientId is null ? clock.ToCompanyDate(e.ReceivedAt.AddMonths(SocialEnquiryRules.KeepMonths)) : null);
    }

    private Task<IReadOnlyDictionary<long, string>> NamesAsync(IEnumerable<WebsiteEnquiry> enquiries, CancellationToken cancellationToken)
        => outcomes.CampaignNamesAsync(
            enquiries.Select(e => SocialLinkRules.CampaignOf(e.Campaign)).OfType<long>().Distinct().ToList(), cancellationToken);

    /// <summary>The platform only when Hourline wrote the link: a source anyone can type isn't proof of where a visit came from.</summary>
    private static SocialPlatform? Platform(WebsiteEnquiry e)
        => SocialLinkRules.IsOurs(e.Campaign) && e.Source is not null ? SocialLinkRules.PlatformOf(e.Source) : null;

    private static bool Paid(WebsiteEnquiry e) => Platform(e) is not null && e.Medium == SocialLinkRules.Paid;
}
