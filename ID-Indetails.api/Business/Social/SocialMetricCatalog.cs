using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Social;

/// <summary>One figure to ask a platform for: its name, the edge it is asked on, and what else the question needs.</summary>
public sealed record SocialMetricProbe(SocialMetricLevel Level, string Metric, string Query = "", string Edge = "insights");

/// <summary>What became of one question.</summary>
public sealed record SocialMetricAnswer(SocialMetricStatus Status, string? Note = null);

/// <summary>
/// Every figure Meta's documentation (Graph API v27.0, read 10 December 2026) offers for the company's own accounts
/// and posts. The availability check asks one of each, so Hourline knows what the real accounts and token give
/// (docs/social-media.md, "What the platforms give"). Pure.
/// </summary>
public static class SocialMetricCatalog
{
    private const string InstagramDay = "period=day&metric_type=total_value";
    private const string InstagramAudience = "period=lifetime&metric_type=total_value&timeframe=this_month&breakdown=country";
    private const string PageDay = "period=day";
    private const string Reel = "video_insights";

    public const string NothingToAsk = "Nothing of this kind went out lately, so there was nothing to ask about.";

    public const int NoteLength = 300;

    public static readonly IReadOnlyList<SocialMetricProbe> All =
    [
        .. Of(SocialMetricLevel.InstagramAccount, InstagramDay,
            "reach", "views", "accounts_engaged", "total_interactions", "likes", "comments", "shares", "saves", "replies", "reposts",
            "profile_links_taps", "follows_and_unfollows"),
        new(SocialMetricLevel.InstagramAccount, "follower_count", "period=day"),
        new(SocialMetricLevel.InstagramAccount, "online_followers", "period=lifetime"),
        .. Of(SocialMetricLevel.InstagramAccount, InstagramAudience,
            "follower_demographics", "engaged_audience_demographics", "reached_audience_demographics"),
        .. Of(SocialMetricLevel.InstagramPost, "",
            "reach", "views", "likes", "comments", "saved", "shares", "reposts", "total_interactions", "profile_visits", "follows",
            "profile_activity", "total_likes", "total_comments", "total_views"),
        .. Of(SocialMetricLevel.InstagramReel, "",
            "reach", "views", "likes", "comments", "saved", "shares", "reposts", "total_interactions", "ig_reels_avg_watch_time",
            "ig_reels_video_view_total_time", "reels_skip_rate", "total_views"),
        .. Of(SocialMetricLevel.InstagramStory, "",
            "reach", "views", "shares", "replies", "navigation", "link_clicks", "profile_visits", "follows", "total_interactions"),
        .. Of(SocialMetricLevel.FacebookPage, PageDay,
            "page_total_media_view_unique", "page_media_view", "page_post_engagements", "page_follows", "page_daily_follows_unique",
            "page_daily_unfollows_unique", "page_views_total", "page_total_actions", "page_video_views", "page_video_view_time",
            "page_actions_post_reactions_total", "page_follows_country", "page_follows_city"),
        .. Of(SocialMetricLevel.FacebookPost, "",
            "post_total_media_view_unique", "post_media_view", "post_clicks", "post_clicks_by_type", "post_reactions_by_type_total"),
        .. OnEdge(SocialMetricLevel.FacebookReel, Reel,
            "blue_reels_play_count", "fb_reels_total_plays", "fb_reels_replay_count", "post_impressions_unique", "post_video_avg_time_watched",
            "post_video_view_time", "post_video_followers", "post_video_social_actions"),
        .. Of(SocialMetricLevel.FacebookStory, "", "post_total_media_view_unique", "post_media_view"),
    ];

    /// <summary>The platform a level belongs to.</summary>
    public static SocialPlatform PlatformOf(SocialMetricLevel level)
        => level is SocialMetricLevel.InstagramAccount or SocialMetricLevel.InstagramPost or SocialMetricLevel.InstagramReel or SocialMetricLevel.InstagramStory
            ? SocialPlatform.Instagram
            : SocialPlatform.Facebook;

    /// <summary>The level of a post's place.</summary>
    public static SocialMetricLevel LevelOf(SocialPlatform platform, SocialPlacement placement)
        => (platform, placement) switch
        {
            (SocialPlatform.Instagram, SocialPlacement.Reel) => SocialMetricLevel.InstagramReel,
            (SocialPlatform.Instagram, SocialPlacement.Story) => SocialMetricLevel.InstagramStory,
            (SocialPlatform.Instagram, _) => SocialMetricLevel.InstagramPost,
            (_, SocialPlacement.Reel) => SocialMetricLevel.FacebookReel,
            (_, SocialPlacement.Story) => SocialMetricLevel.FacebookStory,
            _ => SocialMetricLevel.FacebookPost,
        };

    /// <summary>Whether a level's figures are an account's own, asked on the account itself.</summary>
    public static bool IsAccount(SocialMetricLevel level) => level is SocialMetricLevel.InstagramAccount or SocialMetricLevel.FacebookPage;

    /// <summary>A reason cut to what the table keeps.</summary>
    public static string? Note(string? reason)
        => reason is null ? null : reason.Length <= NoteLength ? reason : reason[..NoteLength];

    private static IEnumerable<SocialMetricProbe> Of(SocialMetricLevel level, string query, params string[] metrics)
        => metrics.Select(metric => new SocialMetricProbe(level, metric, query));

    private static IEnumerable<SocialMetricProbe> OnEdge(SocialMetricLevel level, string edge, params string[] metrics)
        => metrics.Select(metric => new SocialMetricProbe(level, metric, "", edge));
}
