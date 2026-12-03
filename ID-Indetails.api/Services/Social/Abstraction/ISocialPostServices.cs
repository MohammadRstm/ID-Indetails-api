using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;

namespace ID_Indetails.api.Services.Social.Abstraction;

/// <summary>Social media posts (docs/social-media.md, "Posts").</summary>
public interface ISocialPostService
{
    Task<SocialPostsResponse> ListAsync(SocialPostsQuery query, CancellationToken cancellationToken = default);

    Task<SocialPostResponse> GetAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>The accounts a post can go to, the platforms' limits and the kinds of content in use.</summary>
    Task<SocialPostOptionsResponse> OptionsAsync(CancellationToken cancellationToken = default);

    Task<SocialPostResponse> CreateAsync(SocialPostRequest request, CancellationToken cancellationToken = default);

    /// <summary>Changes a draft, or a post that failed everywhere (which becomes a draft again).</summary>
    Task<SocialPostResponse> UpdateAsync(long id, SocialPostRequest request, CancellationToken cancellationToken = default);

    /// <summary>Removes a post that reached no platform.</summary>
    Task DeleteAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Sends a draft out now, once it passes the checks: the publishing job picks it up at once.</summary>
    Task<SocialPostResponse> PublishNowAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Sends again the places that failed.</summary>
    Task<SocialPostResponse> RetryAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Records what became of a place nobody could tell had gone out.</summary>
    Task<SocialPostResponse> ResolveTargetAsync(long id, long targetId, ResolveSocialTargetRequest request, CancellationToken cancellationToken = default);
}

/// <summary>Sends due posts to their platforms. Run by <c>SocialPublishJob</c>.</summary>
public interface ISocialPublisher
{
    /// <summary>Starts the posts whose time has come and sends every target that is ready to go. Returns how many targets it handled.</summary>
    Task<int> RunAsync(CancellationToken cancellationToken = default);
}
