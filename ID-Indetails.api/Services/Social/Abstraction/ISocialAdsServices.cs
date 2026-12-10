using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;

namespace ID_Indetails.api.Services.Social.Abstraction;

/// <summary>
/// Which published posts are worth boosting, from the company's mark and how each post did (docs/social-media.md,
/// "Worth boosting"). A suggestion only.
/// </summary>
public interface ISocialBoostSuggestionService
{
    Task<SocialBoostSuggestionsResponse> GetAsync(CancellationToken cancellationToken = default);
}

/// <summary>The company's Meta ads (docs/social-media.md, "Ads"). Everything needs <c>social_ads:manage</c>.</summary>
public interface ISocialAdsService
{
    Task<SocialAdsResponse> GetAsync(SocialAdsQuery query, CancellationToken cancellationToken = default);

    Task<SocialAdResponse> GetCampaignAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Reads the ad account now. Refused when it was read a few minutes ago.</summary>
    Task<SocialAdsRefreshResponse> RefreshAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Boosts a published place of a post. Each step is made paused and saved; the last switches it on. A step Meta
    /// refuses leaves the boost failed, to be tried again from there.
    /// </summary>
    Task<SocialAdResponse> BoostAsync(BoostSocialPostRequest request, CancellationToken cancellationToken = default);

    Task<SocialAdResponse> RetryAsync(long id, CancellationToken cancellationToken = default);

    Task<SocialAdResponse> PauseAsync(long id, CancellationToken cancellationToken = default);

    Task<SocialAdResponse> ResumeAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Stops a campaign for good: it is archived at Meta and can't be started again.</summary>
    Task<SocialAdResponse> StopAsync(long id, CancellationToken cancellationToken = default);

    Task<SocialAdCapsResponse> GetCapsAsync(CancellationToken cancellationToken = default);

    Task<SocialAdCapsResponse> UpdateCapsAsync(UpdateSocialAdCapsRequest request, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SocialAdTargetingOptionResponse>> TargetingAsync(SocialAdTargetingQuery query, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SocialLeadFormResponse>> LeadFormsAsync(CancellationToken cancellationToken = default);
}

/// <summary>Reads the ad account and the Page's leads into Hourline.</summary>
public interface ISocialAdsReader
{
    /// <summary>Every campaign's status and its recent days. Returns how many campaigns were read.</summary>
    Task<int> ReadAdsAsync(CancellationToken cancellationToken = default);

    /// <summary>New leads from every instant form. Returns how many arrived.</summary>
    Task<int> ReadLeadsAsync(CancellationToken cancellationToken = default);
}

/// <summary>The people who filled in the company's forms. Everything needs <c>social_leads:view</c>.</summary>
public interface ISocialLeadsService
{
    Task<SocialLeadsResponse> ListAsync(SocialLeadsQuery query, CancellationToken cancellationToken = default);

    Task<SocialLeadResponse> GetAsync(long id, CancellationToken cancellationToken = default);

    Task<SocialLeadResponse> UpdateAsync(long id, UpdateSocialLeadRequest request, CancellationToken cancellationToken = default);
}
