using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Services.Email.Implementation;

namespace ID_Indetails.api.Services.Social.Abstraction;

/// <summary>The website's enquiries, kept beside the email each one sends (docs/social-media.md, "Enquiries").</summary>
public interface ISocialEnquiriesService
{
    /// <summary>Keeps a message the contact form just sent, with the tags its visitor arrived by. A tag that isn't a plain one is dropped.</summary>
    Task KeepAsync(WebsiteContactMessage message, string? source, string? medium, string? campaign, CancellationToken cancellationToken = default);

    Task<SocialEnquiriesResponse> ListAsync(SocialEnquiriesQuery query, CancellationToken cancellationToken = default);

    Task<SocialEnquiryResponse> GetAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Marks how an enquiry was handled, and links the client it became.</summary>
    Task<SocialEnquiryResponse> UpdateAsync(long id, UpdateSocialEnquiryRequest request, CancellationToken cancellationToken = default);

    /// <summary>Deletes the enquiries kept past their time that no client came of, and returns how many.</summary>
    Task<int> DeleteExpiredAsync(CancellationToken cancellationToken = default);
}
