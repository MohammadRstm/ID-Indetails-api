using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.Social.Abstraction;

/// <summary>A library item with the name of whoever added it.</summary>
public sealed record SocialAssetRow(SocialAsset Asset, string? UploaderName);

/// <summary>What the library's list is narrowed to.</summary>
public sealed record SocialAssetFilter(string? Search, SocialAssetSource? Source, SocialAssetStatus? Status, int Page, int PageSize);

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

    /// <summary>A page of the library, newest first, and how many items match. Untracked.</summary>
    Task<(IReadOnlyList<SocialAssetRow> Items, int Total)> ListAssetsAsync(SocialAssetFilter filter, CancellationToken cancellationToken = default);

    Task<SocialStorageUsage> UsageAsync(CancellationToken cancellationToken = default);

    /// <summary>The oldest item still waiting for its working copy; null when none is.</summary>
    Task<long?> NextToProcessAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Items whose files have outstayed the days media is kept (added before <paramref name="addedBefore"/>), and
    /// failed ones added before <paramref name="failedBefore"/>, oldest first. Tracked.
    /// </summary>
    Task<IReadOnlyList<SocialAsset>> AssetsToClearAsync(DateTime addedBefore, DateTime failedBefore, int take, CancellationToken cancellationToken = default);

    /// <summary>Which of these were already brought in from a source and are still in the library.</summary>
    Task<IReadOnlyList<long>> ImportedAsync(SocialAssetSource source, IReadOnlyCollection<long> sourceRefs, CancellationToken cancellationToken = default);
}
