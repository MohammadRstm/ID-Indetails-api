using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// The company's Facebook and Instagram ads: their spend and results, boosts of published posts, and the caps on what
/// they may spend. Everything needs <c>social_ads:manage</c>, which only super admins hold by default. Ad spend is a
/// company expense. See docs/social-media.md, "Ads".
/// </summary>
[ApiController]
[Route("api/social/ads")]
[HasPermission(PermissionCodes.SocialAdsManage)]
public sealed class SocialAdsController(ISocialAdsService ads, ISocialBoostSuggestionService suggestions) : ControllerBase
{
    [HttpGet]
    public Task<SocialAdsResponse> Get([FromQuery] SocialAdsQuery query, CancellationToken cancellationToken)
        => ads.GetAsync(query, cancellationToken);

    /// <summary>The posts most worth boosting, ranked by the company's mark and how each did. A suggestion only.</summary>
    [HttpGet("suggestions")]
    public Task<SocialBoostSuggestionsResponse> Suggestions(CancellationToken cancellationToken) => suggestions.GetAsync(cancellationToken);

    [HttpGet("{id:long}")]
    public Task<SocialAdResponse> Campaign(long id, CancellationToken cancellationToken) => ads.GetCampaignAsync(id, cancellationToken);

    /// <summary>Reads the ad account now. Refused when it was read a few minutes ago.</summary>
    [HttpPost("refresh")]
    public Task<SocialAdsRefreshResponse> Refresh(CancellationToken cancellationToken) => ads.RefreshAsync(cancellationToken);

    /// <summary>Boosts a published post. A step Meta refuses leaves the boost failed, with Meta's reason, to try again.</summary>
    [HttpPost("boosts")]
    public Task<SocialAdResponse> Boost([FromBody] BoostSocialPostRequest request, CancellationToken cancellationToken)
        => ads.BoostAsync(request, cancellationToken);

    [HttpPost("{id:long}/retry")]
    public Task<SocialAdResponse> Retry(long id, CancellationToken cancellationToken) => ads.RetryAsync(id, cancellationToken);

    [HttpPost("{id:long}/pause")]
    public Task<SocialAdResponse> Pause(long id, CancellationToken cancellationToken) => ads.PauseAsync(id, cancellationToken);

    [HttpPost("{id:long}/resume")]
    public Task<SocialAdResponse> Resume(long id, CancellationToken cancellationToken) => ads.ResumeAsync(id, cancellationToken);

    /// <summary>Stops an ad for good. It can't be started again.</summary>
    [HttpPost("{id:long}/stop")]
    public Task<SocialAdResponse> Stop(long id, CancellationToken cancellationToken) => ads.StopAsync(id, cancellationToken);

    [HttpGet("caps")]
    public Task<SocialAdCapsResponse> Caps(CancellationToken cancellationToken) => ads.GetCapsAsync(cancellationToken);

    [HttpPut("caps")]
    public Task<SocialAdCapsResponse> UpdateCaps([FromBody] UpdateSocialAdCapsRequest request, CancellationToken cancellationToken)
        => ads.UpdateCapsAsync(request, cancellationToken);

    /// <summary>Countries and cities, or interests, Meta targets by.</summary>
    [HttpGet("targeting")]
    public Task<IReadOnlyList<SocialAdTargetingOptionResponse>> Targeting([FromQuery] SocialAdTargetingQuery query, CancellationToken cancellationToken)
        => ads.TargetingAsync(query, cancellationToken);

    /// <summary>The Page's instant forms a Leads boost can open.</summary>
    [HttpGet("lead-forms")]
    public Task<IReadOnlyList<SocialLeadFormResponse>> LeadForms(CancellationToken cancellationToken) => ads.LeadFormsAsync(cancellationToken);
}
