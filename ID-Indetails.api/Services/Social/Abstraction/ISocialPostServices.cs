using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Services.Social.Abstraction;

/// <summary>Social media posts (docs/social-media.md, "Posts").</summary>
public interface ISocialPostService
{
    Task<SocialPostsResponse> ListAsync(SocialPostsQuery query, CancellationToken cancellationToken = default);

    Task<SocialPostResponse> GetAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>The accounts a post can go to, the platforms' limits and the kinds of content in use.</summary>
    Task<SocialPostOptionsResponse> OptionsAsync(CancellationToken cancellationToken = default);

    Task<SocialPostResponse> CreateAsync(SocialPostRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes a post nothing of which is out. One that failed everywhere becomes a draft again; a scheduled one
    /// changed by someone who doesn't publish goes back to await approval.
    /// </summary>
    Task<SocialPostResponse> UpdateAsync(long id, SocialPostRequest request, CancellationToken cancellationToken = default);

    /// <summary>Removes a post that reached no platform.</summary>
    Task DeleteAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Sends a post for approval, with the time asked for, if any.</summary>
    Task<SocialPostResponse> SubmitAsync(long id, SubmitSocialPostRequest request, CancellationToken cancellationToken = default);

    /// <summary>Approves a post to go out at a time, or gives a scheduled one another time.</summary>
    Task<SocialPostResponse> ScheduleAsync(long id, ScheduleSocialPostRequest request, CancellationToken cancellationToken = default);

    /// <summary>Sends a post that waits for approval back to drafts, with a note for whoever wrote it.</summary>
    Task<SocialPostResponse> ReturnAsync(long id, ReturnSocialPostRequest request, CancellationToken cancellationToken = default);

    /// <summary>Moves a post that waits for approval, or is scheduled, back to drafts.</summary>
    Task<SocialPostResponse> WithdrawAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Sends a post out now, once it passes the checks: the publishing job picks it up at once.</summary>
    Task<SocialPostResponse> PublishNowAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Sends again the places that failed.</summary>
    Task<SocialPostResponse> RetryAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Records what became of a place nobody could tell had gone out.</summary>
    Task<SocialPostResponse> ResolveTargetAsync(long id, long targetId, ResolveSocialTargetRequest request, CancellationToken cancellationToken = default);
}

/// <summary>A post's pictures as edited by hand (docs/social-media.md, "The image editor").</summary>
public interface ISocialPostPictureService
{
    /// <summary>A picture's ready file for a shape, with the editor's saved state.</summary>
    Task<SocialRenderDetailResponse> GetAsync(long postId, long mediaId, SocialShape shape, CancellationToken cancellationToken = default);

    /// <summary>Keeps what the editor made as the picture's ready file for a shape.</summary>
    Task SaveAsync(long postId, long mediaId, SocialShape shape, Stream picture, string? designState, CancellationToken cancellationToken = default);

    /// <summary>Drops a picture's ready file for a shape, so it is fitted automatically again.</summary>
    Task RemoveAsync(long postId, long mediaId, SocialShape shape, CancellationToken cancellationToken = default);
}

/// <summary>The Social media calendar (docs/social-media.md, "The calendar").</summary>
public interface ISocialCalendarService
{
    Task<SocialCalendarResponse> GetAsync(SocialCalendarQuery query, CancellationToken cancellationToken = default);

    /// <summary>The Instagram profile as it will look: what is still to come, then what is out.</summary>
    Task<SocialGridResponse> GridAsync(CancellationToken cancellationToken = default);
}

/// <summary>The daily look at the connection to Meta. Run by <c>SocialConnectionJob</c>.</summary>
public interface ISocialConnectionWatch
{
    /// <summary>Checks the connection and tells whoever publishes when something needs attention. Returns how many things do.</summary>
    Task<int> CheckAsync(CancellationToken cancellationToken = default);
}

/// <summary>Sends due posts to their platforms. Run by <c>SocialPublishJob</c>.</summary>
public interface ISocialPublisher
{
    /// <summary>Starts the posts whose time has come and sends every target that is ready to go. Returns how many targets it handled.</summary>
    Task<int> RunAsync(CancellationToken cancellationToken = default);
}
