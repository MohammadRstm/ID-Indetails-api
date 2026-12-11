using System.Text.Json;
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
using ID_Indetails.api.Services.Social.Abstraction;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// The people who filled in the company's instant forms (docs/social-media.md, "Leads"): listed newest first, each
/// marked as contacted, a new client (linked to the client made from it) or not interested.
/// </summary>
public sealed class SocialLeadsService(
    ISocialAdsRepository ads,
    IClientRepository clients,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork,
    IClock clock) : ISocialLeadsService
{
    private const string NotFound = "That lead doesn't exist.";

    public async Task<SocialLeadsResponse> ListAsync(SocialLeadsQuery query, CancellationToken cancellationToken = default)
    {
        var (leads, total) = await ads.ListLeadsAsync(
            new SocialLeadFilter(query.Status, query.CampaignId, query.Search, (query.Page - 1) * query.PageSize, query.PageSize), cancellationToken);
        return new SocialLeadsResponse(
            leads.Select(l => new SocialLeadRowResponse(
                l.Id, l.FullName, l.Phone, l.Email, l.FormName, l.CampaignId, l.Campaign?.Name, l.SentAt, l.Status, l.ClientId, !string.IsNullOrEmpty(l.Note),
                AnswersOf(l)))
                .ToList(),
            query.Page,
            query.PageSize,
            total,
            await ads.NewLeadsAsync(cancellationToken));
    }

    public async Task<SocialLeadResponse> GetAsync(long id, CancellationToken cancellationToken = default)
        => await ResponseAsync(await ads.GetLeadAsync(id, cancellationToken: cancellationToken) ?? throw new NotFoundException(NotFound), cancellationToken);

    public async Task<SocialLeadResponse> UpdateAsync(long id, UpdateSocialLeadRequest request, CancellationToken cancellationToken = default)
    {
        var lead = await ads.GetLeadAsync(id, forUpdate: true, cancellationToken) ?? throw new NotFoundException(NotFound);
        if (request.ClientId is { } clientId && !await ads.ClientExistsAsync(clientId, cancellationToken))
        {
            throw new RequestValidationException(ErrorCodes.ValidationFailed, "clientId", "That client doesn't exist.");
        }

        lead.Status = request.Status;
        lead.Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        lead.ClientId = request.Status == SocialLeadStatus.BecameClient ? request.ClientId : null;
        lead.HandledById = currentUser.Id;
        lead.HandledAt = clock.UtcNow;
        // the client it became found the company through a lead ad, unless someone already said how
        if (lead.ClientId is { } becameClient && await clients.GetForUpdateAsync(becameClient, cancellationToken) is { Source: null } client)
        {
            client.Source = ClientSource.LeadAd;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await ResponseAsync(lead, cancellationToken);
    }

    private async Task<SocialLeadResponse> ResponseAsync(SocialLead lead, CancellationToken cancellationToken)
        => new(
            lead.Id, lead.FullName, lead.Phone, lead.Email, lead.FormName, lead.CampaignId, lead.Campaign?.Name, lead.SentAt, lead.ReceivedAt,
            lead.Status, lead.Note,
            lead.HandledById is { } by ? await ads.PersonNameAsync(by, cancellationToken) : null,
            lead.HandledAt,
            lead.ClientId,
            AnswersOf(lead));

    private static IReadOnlyList<SocialLeadAnswer> AnswersOf(SocialLead lead)
        => lead.Answers is null ? [] : JsonSerializer.Deserialize<List<SocialLeadAnswer>>(lead.Answers, SocialAdRules.Json) ?? [];
}
