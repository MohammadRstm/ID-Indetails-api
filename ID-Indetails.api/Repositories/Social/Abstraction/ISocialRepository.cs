using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.Social.Abstraction;

/// <summary>A library item with the name of whoever added it.</summary>
public sealed record SocialAssetRow(SocialAsset Asset, string? UploaderName);

/// <summary>What the library's list is narrowed to.</summary>
public sealed record SocialAssetFilter(string? Search, SocialAssetSource? Source, SocialAssetStatus? Status, int Page, int PageSize, SocialAssetKind? Kind = null);

/// <summary>How much the library holds in storage.</summary>
public sealed record SocialStorageUsage(int Items, long Bytes);

public interface ISocialRepository
{
    /// <summary>The settings row, or null while nothing was saved yet. Tracked only when it is to be changed.</summary>
    Task<SocialSettings?> GetSettingsAsync(bool forUpdate = false, CancellationToken cancellationToken = default);

    void AddSettings(SocialSettings settings);

    /// <summary>Every platform account ever found, Facebook first. Tracked only when they are to be changed.</summary>
    Task<IReadOnlyList<SocialAccount>> ListAccountsAsync(bool forUpdate = false, CancellationToken cancellationToken = default);

    void AddAccount(SocialAccount account);

    /// <summary>The upload a person started with this token, whatever became of it. Tracked.</summary>
    Task<SocialUpload?> FindUploadAsync(long userId, string clientToken, CancellationToken cancellationToken = default);

    /// <summary>Tracked.</summary>
    Task<SocialUpload?> GetUploadAsync(long id, CancellationToken cancellationToken = default);

    void AddUpload(SocialUpload upload);

    void RemoveUpload(SocialUpload upload);

    /// <summary>
    /// Uploads to clear away, oldest first: those still on their way with nothing since <paramref name="abandonedBefore"/>,
    /// and those that ended before <paramref name="endedBefore"/>. Tracked.
    /// </summary>
    Task<IReadOnlyList<SocialUpload>> UploadsToClearAsync(DateTime abandonedBefore, DateTime endedBefore, int take, CancellationToken cancellationToken = default);

    void AddAsset(SocialAsset asset);

    /// <summary>A library item that wasn't removed. Tracked only when it is to be changed.</summary>
    Task<SocialAsset?> GetAssetAsync(long id, bool forUpdate = false, CancellationToken cancellationToken = default);

    Task<SocialAssetRow?> GetAssetRowAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>The library items brought in from these sources (a website picture's file id, a project file's item id), by source.</summary>
    Task<IReadOnlyDictionary<long, long>> AssetIdsBySourceAsync(
        SocialAssetSource source, IReadOnlyCollection<long> sourceRefs, CancellationToken cancellationToken = default);

    /// <summary>A page of the library, newest first, and how many items match. Untracked.</summary>
    Task<(IReadOnlyList<SocialAssetRow> Items, int Total)> ListAssetsAsync(SocialAssetFilter filter, CancellationToken cancellationToken = default);

    Task<SocialStorageUsage> UsageAsync(CancellationToken cancellationToken = default);

    /// <summary>The oldest item still waiting for its working copy; null when none is.</summary>
    Task<long?> NextToProcessAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Items whose files have outstayed the days media is kept, and failed ones added before
    /// <paramref name="failedBefore"/>, oldest first. An item has outstayed them when it was added before
    /// <paramref name="keptSince"/>, is in no post still to go out, and no post using it went out since then. Tracked.
    /// </summary>
    Task<IReadOnlyList<SocialAsset>> AssetsToClearAsync(
        DateTime keptSince, DateTime failedBefore, long? logoAssetId, int take, CancellationToken cancellationToken = default);

    /// <summary>Several library items by id, removed ones too (a post keeps showing a picture whose files are gone). Untracked.</summary>
    Task<IReadOnlyList<SocialAsset>> GetAssetsAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default);

    /// <summary>Which of these were already brought in from a source and are still in the library.</summary>
    Task<IReadOnlyList<long>> ImportedAsync(SocialAssetSource source, IReadOnlyCollection<long> sourceRefs, CancellationToken cancellationToken = default);
}

/// <summary>What the posts list is narrowed to. <paramref name="From"/> and <paramref name="To"/> bound the day a post goes or went out.</summary>
public sealed record SocialPostFilter(
    SocialPostStatus? Status, DateTime? From, DateTime? To, int Page, int PageSize, long? CampaignId = null,
    string? Search = null, SocialPlatform? Platform = null);

/// <summary>How a library item is used by posts, which decides when its files may go.</summary>
/// <param name="InOpenPost">In a post that hasn't finished going out.</param>
/// <param name="LastPublishedAt">When the last post using it went out; null when none has.</param>
public sealed record SocialAssetUse(long AssetId, bool InOpenPost, DateTime? LastPublishedAt);

/// <summary>A scheduled post whose time has come.</summary>
public sealed record SocialDuePost(long Id, DateTime ScheduledAt);

/// <summary>A post's video that has to be fitted to 9:16 before the post can go out.</summary>
public sealed record SocialVideoToFit(long PostId, long MediaId);

/// <summary>What making a video's ready file needs.</summary>
/// <param name="StorageKey">Where the file goes, as its row says now: a cut changed meanwhile has another.</param>
public sealed record SocialVideoJob(long RenderId, long PostId, string StorageKey, string? DesignState, string? WorkingKey, int? DurationMs);

/// <summary>Posts, their pictures and their targets.</summary>
public interface ISocialPostRepository
{
    void Add(SocialPost post);

    /// <summary>A post that wasn't removed, with its pictures (their library items and ready files) and targets (their accounts).</summary>
    Task<SocialPost?> GetAsync(long id, bool forUpdate = false, CancellationToken cancellationToken = default);

    /// <summary>A page of posts, most recently changed first, and how many match. Untracked.</summary>
    Task<(IReadOnlyList<SocialPost> Items, int Total)> ListAsync(SocialPostFilter filter, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<long, string>> NamesAsync(IReadOnlyCollection<long> userIds, CancellationToken cancellationToken = default);

    /// <summary>The pillars posts already use, most used first.</summary>
    Task<IReadOnlyList<string>> PillarsAsync(CancellationToken cancellationToken = default);

    void Remove(SocialPostMedia media);

    void Remove(SocialPostTarget target);

    void Remove(SocialRender render);

    /// <summary>
    /// Locks a post's row until the current transaction ends (<c>SELECT … FOR UPDATE</c>), so it is changed by one
    /// request at a time and never while the publishing job starts it.
    /// </summary>
    Task LockAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Scheduled posts whose time has come, earliest first.</summary>
    Task<IReadOnlyList<SocialDuePost>> DueAsync(DateTime now, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes a due post out of "scheduled" in one step: it starts going out (<c>publishing</c>), or it has failed
    /// (too late to send). False when it is no longer scheduled: someone took it back or changed its time a moment ago.
    /// </summary>
    Task<bool> StartAsync(long id, SocialPostStatus status, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>Marks every target of a post still to send as missed.</summary>
    Task MissTargetsAsync(long postId, string note, CancellationToken cancellationToken = default);

    /// <summary>
    /// The posts that go or went out in a span of time (see <c>SocialPostFlow.CalendarTime</c>), earliest first, with
    /// their pictures' library items and their targets' accounts. Untracked.
    /// </summary>
    Task<IReadOnlyList<SocialPost>> CalendarAsync(DateTime fromUtc, DateTime toUtc, int take, CancellationToken cancellationToken = default);

    /// <summary>Posts with pictures still to go to an Instagram feed at a set time, the last to go out first. Untracked.</summary>
    Task<IReadOnlyList<SocialPost>> GridUpcomingAsync(int take, CancellationToken cancellationToken = default);

    /// <summary>Posts with pictures that are out on an Instagram feed, newest first. Untracked.</summary>
    Task<IReadOnlyList<SocialPost>> GridPublishedAsync(int take, CancellationToken cancellationToken = default);

    /// <summary>The next target to send: pending, of a post that is going out, and not waiting to be tried later.</summary>
    Task<long?> NextTargetAsync(DateTime now, CancellationToken cancellationToken = default);

    /// <summary>Targets left "publishing" since before <paramref name="startedBefore"/>: a restart cut them off.</summary>
    Task<IReadOnlyList<long>> StaleTargetsAsync(DateTime startedBefore, CancellationToken cancellationToken = default);

    /// <summary>Takes a pending target for this run. False when another run took it first.</summary>
    Task<bool> ClaimTargetAsync(long targetId, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>A target with its post (pictures, library items, ready files, every target) and its account. Tracked.</summary>
    Task<SocialPostTarget?> GetTargetAsync(long targetId, CancellationToken cancellationToken = default);

    /// <summary>How posts use these library items.</summary>
    Task<IReadOnlyDictionary<long, SocialAssetUse>> AssetUsesAsync(IReadOnlyCollection<long> assetIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// The ready files of posts that finished going out before <paramref name="publishedBefore"/>, to delete from
    /// storage. Tracked.
    /// </summary>
    Task<IReadOnlyList<SocialRender>> RendersToClearAsync(DateTime publishedBefore, int take, CancellationToken cancellationToken = default);

    /// <summary>How many posts a person scheduled with a notice since a moment, and that still stand so.</summary>
    Task<int> CountScheduledWithNoticeSinceAsync(long userId, DateTime since, CancellationToken cancellationToken = default);

    /// <summary>The oldest video file still to be made: a cut someone saved, or an automatic fit that was asked for.</summary>
    Task<long?> NextVideoRenderAsync(CancellationToken cancellationToken = default);

    /// <summary>A video of a post waiting to go out that nobody cut and that isn't 9:16; null when there is none.</summary>
    Task<SocialVideoToFit?> NextVideoToFitAsync(CancellationToken cancellationToken = default);

    /// <summary>What making a video's ready file needs; null when its row is gone.</summary>
    Task<SocialVideoJob?> GetVideoJobAsync(long renderId, CancellationToken cancellationToken = default);

    /// <summary>A ready file's row, to change.</summary>
    Task<SocialRender?> GetRenderAsync(long renderId, CancellationToken cancellationToken = default);
}

/// <summary>Campaigns and the posts that point at them.</summary>
public interface ISocialCampaignRepository
{
    void Add(SocialCampaign campaign);

    /// <summary>A campaign that wasn't removed.</summary>
    Task<SocialCampaign?> GetAsync(long id, bool forUpdate = false, CancellationToken cancellationToken = default);

    /// <summary>The newest campaigns. Untracked.</summary>
    Task<IReadOnlyList<SocialCampaign>> ListAsync(int take, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<long, string>> NamesAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<long, SocialCampaignRules.PostCounts>> PostCountsAsync(
        IReadOnlyCollection<long> campaignIds, CancellationToken cancellationToken = default);

    /// <summary>A campaign's posts in the order they go out, the ones with no time last, as a list shows them. Untracked.</summary>
    Task<IReadOnlyList<SocialPost>> PostsAsync(long campaignId, int take, CancellationToken cancellationToken = default);

    /// <summary>Takes every post out of a campaign.</summary>
    Task ReleasePostsAsync(long campaignId, CancellationToken cancellationToken = default);

    /// <summary>The website projects a campaign is already about.</summary>
    Task<IReadOnlySet<long>> PlannedWebsiteProjectIdsAsync(CancellationToken cancellationToken = default);

    /// <summary>Puts a post in a campaign or takes it out. False when the post doesn't exist.</summary>
    Task<bool> SetPostCampaignAsync(long postId, long? campaignId, CancellationToken cancellationToken = default);
}

/// <summary>A place of a post that is out, whose figures the platform can be asked for.</summary>
public sealed record SocialTargetToRead(long Id, SocialPlatform Platform, SocialPlacement Placement, string ExternalId);

/// <summary>A place that is out and has no item yet.</summary>
public sealed record SocialTargetWithoutItem(
    long Id, long AccountId, SocialPlacement Placement, string ExternalId, DateTime PublishedAt, string? Permalink, int MediaCount, bool Video);

/// <summary>Something that went out, whose figures the platform can be asked for.</summary>
public sealed record SocialItemToRead(long Id, SocialPlatform Platform, SocialItemFormat Format, string ExternalId, DateTime PublishedAt);

/// <summary>Something that went out, with every reading of it, oldest first.</summary>
/// <param name="Boosted">It ran as an ad at some time.</param>
public sealed record SocialItemHistory(
    long ItemId, long? TargetId, long AccountId, SocialItemFormat Format, bool Boosted, DateTime PublishedAt, IReadOnlyList<SocialPostMetric> Readings);

/// <summary>The figures read from the platforms: one reading a day for each account and each place of a post.</summary>
public interface ISocialAnalyticsRepository
{
    /// <summary>What went out in a span of time, each with its readings.</summary>
    Task<IReadOnlyList<SocialItemHistory>> ItemHistoriesAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);

    /// <summary>The places that went out since <paramref name="publishedSince"/> and that the platform gave an id for, newest first.</summary>
    Task<IReadOnlyList<SocialTargetToRead>> TargetsToReadAsync(DateTime publishedSince, CancellationToken cancellationToken = default);

    /// <summary>The places that are out and have no item yet, with what tells an item's format.</summary>
    Task<IReadOnlyList<SocialTargetWithoutItem>> TargetsWithoutItemAsync(CancellationToken cancellationToken = default);

    void Add(SocialPublishedItem item);

    /// <summary>The items that went out since <paramref name="publishedSince"/> on accounts that work, newest first.</summary>
    Task<IReadOnlyList<SocialItemToRead>> ItemsToReadAsync(DateTime publishedSince, CancellationToken cancellationToken = default);

    /// <summary>An item's reading of a day, tracked; null when there is none yet.</summary>
    Task<SocialPostMetric?> GetPostMetricAsync(long itemId, DateOnly day, CancellationToken cancellationToken = default);

    Task<SocialAccountMetric?> GetAccountMetricAsync(long accountId, DateOnly day, CancellationToken cancellationToken = default);

    void Add(SocialPostMetric metric);

    void Add(SocialAccountMetric metric);

    /// <summary>Puts an account's split figures of a day in place of what that day already holds.</summary>
    Task ReplaceBreakdownsAsync(long accountId, DateOnly day, IReadOnlyList<SocialAccountBreakdown> rows, CancellationToken cancellationToken = default);

    /// <summary>The day of an account's latest audience snapshot; null when it has none.</summary>
    Task<DateOnly?> LatestAudienceDayAsync(long accountId, CancellationToken cancellationToken = default);

    void Add(SocialAudienceSnapshot snapshot);

    /// <summary>Each account's latest audience snapshot taken on or before a day.</summary>
    Task<IReadOnlyList<SocialAudienceSnapshot>> LatestAudienceAsync(DateOnly upTo, CancellationToken cancellationToken = default);

    /// <summary>The accounts' daily splits over a span of days.</summary>
    Task<IReadOnlyList<SocialAccountBreakdown>> BreakdownsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    /// <summary>Posts with a place that went out in the span, latest first, as a list shows them. Untracked.</summary>
    Task<IReadOnlyList<SocialPost>> PublishedPostsAsync(DateTime fromUtc, DateTime toUtc, int take, CancellationToken cancellationToken = default);

    /// <summary>Each place's latest reading, by the place's id.</summary>
    Task<IReadOnlyDictionary<long, SocialPostMetric>> LatestPostMetricsAsync(IReadOnlyCollection<long> targetIds, CancellationToken cancellationToken = default);

    /// <summary>Every reading of these places, oldest first, by the place's id.</summary>
    Task<ILookup<long, SocialPostMetric>> PostMetricsAsync(IReadOnlyCollection<long> targetIds, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SocialAccountMetric>> AccountMetricsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    /// <summary>When figures were last read; null before the first reading.</summary>
    Task<DateTime?> LastReadAtAsync(CancellationToken cancellationToken = default);

    /// <summary>What the platforms gave the last time each figure was asked for. Tracked when <paramref name="forUpdate"/>.</summary>
    Task<IReadOnlyList<SocialMetricCheck>> MetricChecksAsync(bool forUpdate = false, CancellationToken cancellationToken = default);

    void Add(SocialMetricCheck check);
}
