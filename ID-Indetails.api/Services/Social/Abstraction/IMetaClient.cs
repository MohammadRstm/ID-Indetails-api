using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Services.Social.Abstraction;

/// <summary>
/// Meta's Graph API, as the Social media area uses it. A call Meta refuses (a wrong ID, a token it no longer accepts)
/// throws <see cref="MetaRefusedException"/>; one that can't be made, times out or meets a failing or limiting Meta
/// throws <c>ServiceUnavailableException</c> (<c>social_unavailable</c>). The tests use a fake and never call Meta.
/// </summary>
public interface IMetaClient
{
    /// <summary>What Meta says about the configured access token: whether it still works, what it may do, when it ends.</summary>
    Task<MetaToken> InspectTokenAsync(CancellationToken cancellationToken = default);

    /// <summary>The configured Facebook Page, with the Instagram account linked to it.</summary>
    Task<MetaPage> GetPageAsync(CancellationToken cancellationToken = default);

    /// <summary>How much of Instagram's daily publishing allowance is used.</summary>
    Task<MetaQuota> GetInstagramQuotaAsync(string instagramAccountId, CancellationToken cancellationToken = default);

    /// <summary>The Page's own access token, which every call that publishes to the Page needs. Never kept beyond one publishing run.</summary>
    Task<string> GetPageTokenAsync(CancellationToken cancellationToken = default);

    Task<MetaPagePhoto> AddPagePhotoAsync(string pageToken, MetaPagePhotoRequest request, CancellationToken cancellationToken = default);

    /// <summary>Publishes a post on the Page: its text, with the pictures uploaded before. Returns the post's id.</summary>
    Task<string> AddPagePostAsync(string pageToken, string message, IReadOnlyList<string> photoIds, CancellationToken cancellationToken = default);

    /// <summary>Publishes a picture uploaded before as a story of the Page. Returns the story's post id.</summary>
    Task<string> AddPagePhotoStoryAsync(string pageToken, string photoId, CancellationToken cancellationToken = default);

    /// <summary>The address of a Page post; null when Meta doesn't give one.</summary>
    Task<string?> GetPagePostLinkAsync(string pageToken, string postId, CancellationToken cancellationToken = default);

    /// <summary>Opens the upload of a video for the Page: a reel, or a story. Returns Facebook's id of the video to be.</summary>
    Task<string> StartPageVideoAsync(string pageToken, bool story, CancellationToken cancellationToken = default);

    /// <summary>Has Facebook fetch the video's file from <paramref name="fileUrl"/>. It answers once it has it.</summary>
    Task UploadPageVideoAsync(string pageToken, string videoId, string fileUrl, CancellationToken cancellationToken = default);

    /// <summary>Publishes an uploaded video as a reel (with its text) or as a story. Returns the id of what it made.</summary>
    Task<string> FinishPageVideoAsync(string pageToken, string videoId, bool story, string? description, CancellationToken cancellationToken = default);

    /// <summary>The address of a Page's video; null when Meta doesn't give one.</summary>
    Task<string?> GetPageVideoLinkAsync(string pageToken, string videoId, CancellationToken cancellationToken = default);

    /// <summary>Has Instagram prepare something to publish (a container). Returns the container's id.</summary>
    Task<string> AddInstagramContainerAsync(string instagramAccountId, MetaContainerRequest request, CancellationToken cancellationToken = default);

    /// <summary>Where a container stands: <c>FINISHED</c> (ready to publish), <c>IN_PROGRESS</c>, <c>PUBLISHED</c>, <c>ERROR</c> or <c>EXPIRED</c>.</summary>
    Task<string> GetInstagramContainerStatusAsync(string containerId, CancellationToken cancellationToken = default);

    /// <summary>Publishes a prepared container. Returns the published media's id.</summary>
    Task<string> PublishInstagramContainerAsync(string instagramAccountId, string containerId, CancellationToken cancellationToken = default);

    /// <summary>The address of a published Instagram post; null when Meta doesn't give one.</summary>
    Task<string?> GetInstagramMediaLinkAsync(string mediaId, CancellationToken cancellationToken = default);

    /// <summary>How a Page post is doing: its reactions, comments and shares, and its reach and views where Meta still gives them.</summary>
    Task<MetaPostFigures> GetPagePostFiguresAsync(string pageToken, string postId, SocialItemFormat format, CancellationToken cancellationToken = default);

    /// <summary>How an Instagram post, reel or story is doing: each kind has its own figures. A story's last a day.</summary>
    Task<MetaPostFigures> GetInstagramMediaFiguresAsync(string mediaId, SocialItemFormat format, CancellationToken cancellationToken = default);

    /// <summary>The Page's followers, and its viewers (its reach) and views of the last day where Meta gives them.</summary>
    Task<MetaAccountFigures> GetPageFiguresAsync(string pageToken, CancellationToken cancellationToken = default);

    /// <summary>The Instagram account's followers, and its reach and views of the last day where Meta gives them.</summary>
    Task<MetaAccountFigures> GetInstagramAccountFiguresAsync(string instagramAccountId, CancellationToken cancellationToken = default);

    /// <summary>
    /// One of the Instagram account's figures split one way (<paramref name="breakdown"/>), each part under Instagram's
    /// own key. <paramref name="query"/> says the period. Empty when Instagram gives nothing or refuses the figure.
    /// </summary>
    Task<IReadOnlyList<MetaPart>> GetInstagramPartsAsync(
        string instagramAccountId, string metric, string breakdown, string query, CancellationToken cancellationToken = default);

    /// <summary>One of the Page's figures that Meta gives already split (its followers by country or city). Empty when it gives nothing.</summary>
    Task<IReadOnlyList<MetaPart>> GetPagePartsAsync(string pageToken, string metric, CancellationToken cancellationToken = default);

    /// <summary>
    /// Asks for one figure of an account or a post, to learn whether Meta gives it. A refusal is an answer here, with
    /// Meta's reason; only a Meta that can't be reached throws. <paramref name="pageToken"/> is given for the Page's own.
    /// </summary>
    Task<SocialMetricAnswer> AskMetricAsync(string objectId, SocialMetricProbe probe, string? pageToken = null, CancellationToken cancellationToken = default);

    // Ads (Meta's Marketing API), on the ad account named by its path (act_ and its number)

    /// <summary>The ad account: its currency, and whether it can run ads.</summary>
    Task<MetaAdAccount> GetAdAccountAsync(string accountPath, CancellationToken cancellationToken = default);

    /// <summary>Every campaign on the ad account, however it was made.</summary>
    Task<IReadOnlyList<MetaAdCampaign>> ListAdCampaignsAsync(string accountPath, CancellationToken cancellationToken = default);

    /// <summary>A campaign's spend and results, day by day, from <paramref name="from"/> to <paramref name="to"/>.</summary>
    Task<IReadOnlyList<MetaAdDay>> GetAdCampaignDaysAsync(string campaignId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    /// <summary>A campaign's days split one way: <paramref name="breakdowns"/> are Meta's own names, comma separated.</summary>
    Task<IReadOnlyList<MetaAdPart>> GetAdCampaignPartsAsync(
        string campaignId, string breakdowns, DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    /// <summary>Makes a campaign, paused. Returns its id.</summary>
    Task<string> CreateAdCampaignAsync(string accountPath, MetaCampaignRequest request, CancellationToken cancellationToken = default);

    /// <summary>Makes an ad set in a campaign, paused. Returns its id.</summary>
    Task<string> CreateAdSetAsync(string accountPath, MetaAdSetRequest request, CancellationToken cancellationToken = default);

    /// <summary>Makes the ad in an ad set, paused, from an existing post. Returns its id.</summary>
    Task<string> CreateAdAsync(string accountPath, MetaAdRequest request, CancellationToken cancellationToken = default);

    /// <summary>Sets a campaign's, ad set's or ad's status: <c>ACTIVE</c>, <c>PAUSED</c> or <c>ARCHIVED</c>.</summary>
    Task SetAdStatusAsync(string objectId, string status, CancellationToken cancellationToken = default);

    /// <summary>Places (<c>place</c>: countries and cities) or interests (<c>interest</c>) Meta targets by, matching <paramref name="query"/>.</summary>
    Task<IReadOnlyList<MetaTargetingOption>> SearchAdTargetingAsync(string kind, string query, CancellationToken cancellationToken = default);

    /// <summary>The Page's instant forms.</summary>
    Task<IReadOnlyList<MetaLeadForm>> ListLeadFormsAsync(string pageToken, CancellationToken cancellationToken = default);

    /// <summary>The leads an instant form received after <paramref name="since"/>.</summary>
    Task<IReadOnlyList<MetaLead>> ListLeadsAsync(string pageToken, string formId, DateTime since, CancellationToken cancellationToken = default);
}

/// <summary>Meta answered a call with a refusal. The message is Meta's own.</summary>
public sealed class MetaRefusedException(int status, int? code, string message, string? userMessage = null) : Exception(message)
{
    /// <summary>What Meta wrote for the person using the app, when it wrote something.</summary>
    public string? UserMessage { get; } = userMessage;

    public int Status { get; } = status;

    /// <summary>Meta's own error code, such as 190 for a token it no longer accepts.</summary>
    public int? Code { get; } = code;
}
