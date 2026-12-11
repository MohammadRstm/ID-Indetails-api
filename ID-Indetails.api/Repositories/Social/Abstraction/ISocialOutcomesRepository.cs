using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.Social.Abstraction;

public sealed record WebsiteEnquiryFilter(SocialLeadStatus? Status, string? Search, int Skip, int Take);

public sealed record WebsiteEnquiryTrace(string? Source, string? Campaign, long? ClientId);

/// <summary>What social media led to outside the platforms: the website visits its tagged links brought, and the enquiries.</summary>
public interface ISocialOutcomesRepository
{
    /// <summary>Puts <paramref name="rows"/> in place of every stored visit of the days from..to. Saves nothing.</summary>
    Task ReplaceVisitsAsync(DateOnly from, DateOnly to, IReadOnlyList<SocialLinkVisit> rows, CancellationToken cancellationToken = default);

    /// <summary>The visits of the days from..to. Untracked.</summary>
    Task<IReadOnlyList<SocialLinkVisit>> VisitsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    /// <summary>When the visits were last read, or null when they never were.</summary>
    Task<DateTime?> VisitsReadAtAsync(CancellationToken cancellationToken = default);

    void AddEnquiry(WebsiteEnquiry enquiry);

    /// <summary>The newest enquiries first. Untracked.</summary>
    Task<(IReadOnlyList<WebsiteEnquiry> Enquiries, int Total)> ListEnquiriesAsync(WebsiteEnquiryFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Where each enquiry received from..to came from, and the client it became: no personal details.</summary>
    Task<IReadOnlyList<WebsiteEnquiryTrace>> EnquiryTracesAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);

    Task<int> NewEnquiriesAsync(CancellationToken cancellationToken = default);

    Task<WebsiteEnquiry?> GetEnquiryAsync(long id, bool forUpdate = false, CancellationToken cancellationToken = default);

    /// <summary>Deletes every enquiry that arrived before <paramref name="before"/> and was never linked to a client. Saves at once.</summary>
    Task<int> DeleteEnquiriesAsync(DateTime before, CancellationToken cancellationToken = default);

    /// <summary>The names of the content campaigns among <paramref name="ids"/>, removed ones included: an enquiry keeps the name it came by.</summary>
    Task<IReadOnlyDictionary<long, string>> CampaignNamesAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default);

    Task<bool> ClientExistsAsync(long clientId, CancellationToken cancellationToken = default);

    Task<string?> PersonNameAsync(long userId, CancellationToken cancellationToken = default);
}
