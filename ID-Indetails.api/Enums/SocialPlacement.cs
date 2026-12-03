namespace ID_Indetails.api.Enums;

/// <summary>Where on a platform a post goes. Stored as snake_case.</summary>
public enum SocialPlacement
{
    /// <summary>The Page's posts, or the Instagram grid: one picture or several.</summary>
    Feed,

    /// <summary>A story: one picture, gone after 24 hours.</summary>
    Story,

    /// <summary>A reel: one video.</summary>
    Reel,
}
