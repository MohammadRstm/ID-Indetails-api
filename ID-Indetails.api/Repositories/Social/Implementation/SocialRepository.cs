using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Social.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.Social.Implementation;

public sealed class SocialRepository(IdIndetailsDbContext db) : ISocialRepository
{
    public Task<SocialSettings?> GetSettingsAsync(bool forUpdate = false, CancellationToken cancellationToken = default)
        => (forUpdate ? db.SocialSettings : db.SocialSettings.AsNoTracking()).SingleOrDefaultAsync(cancellationToken);

    public void AddSettings(SocialSettings settings) => db.SocialSettings.Add(settings);

    public async Task<IReadOnlyList<SocialAccount>> ListAccountsAsync(bool forUpdate = false, CancellationToken cancellationToken = default)
        => await (forUpdate ? db.SocialAccounts : db.SocialAccounts.AsNoTracking())
            .OrderBy(a => a.Platform).ThenBy(a => a.Id)
            .ToListAsync(cancellationToken);

    public void AddAccount(SocialAccount account) => db.SocialAccounts.Add(account);

    public Task<SocialUpload?> FindUploadAsync(long userId, string clientToken, CancellationToken cancellationToken = default)
        => db.SocialUploads.SingleOrDefaultAsync(u => u.CreatedById == userId && u.ClientToken == clientToken, cancellationToken);

    public Task<SocialUpload?> GetUploadAsync(long id, CancellationToken cancellationToken = default)
        => db.SocialUploads.SingleOrDefaultAsync(u => u.Id == id, cancellationToken);

    public void AddUpload(SocialUpload upload) => db.SocialUploads.Add(upload);

    public void RemoveUpload(SocialUpload upload) => db.SocialUploads.Remove(upload);

    public async Task<IReadOnlyList<SocialUpload>> UploadsToClearAsync(
        DateTime abandonedBefore, DateTime endedBefore, int take, CancellationToken cancellationToken = default)
        => await db.SocialUploads
            .Where(u => (u.Status == PortalUploadStatus.Uploading && u.LastActivityAt < abandonedBefore)
                || (u.Status != PortalUploadStatus.Uploading && u.LastActivityAt < endedBefore))
            .OrderBy(u => u.LastActivityAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    public void AddAsset(SocialAsset asset) => db.SocialAssets.Add(asset);

    public Task<SocialAsset?> GetAssetAsync(long id, bool forUpdate = false, CancellationToken cancellationToken = default)
        => (forUpdate ? db.SocialAssets : db.SocialAssets.AsNoTracking())
            .SingleOrDefaultAsync(a => a.Id == id && a.DeletedAt == null, cancellationToken);

    public Task<SocialAssetRow?> GetAssetRowAsync(long id, CancellationToken cancellationToken = default)
        => Rows(db.SocialAssets.AsNoTracking().Where(a => a.Id == id && a.DeletedAt == null)).SingleOrDefaultAsync(cancellationToken);

    public async Task<(IReadOnlyList<SocialAssetRow> Items, int Total)> ListAssetsAsync(SocialAssetFilter filter, CancellationToken cancellationToken = default)
    {
        var assets = db.SocialAssets.AsNoTracking().Where(a => a.DeletedAt == null);
        if (filter.Source is { } source)
        {
            assets = assets.Where(a => a.Source == source);
        }

        if (filter.Status is { } status)
        {
            assets = assets.Where(a => a.Status == status);
        }

        if (filter.Kind is { } kind)
        {
            assets = assets.Where(a => a.Kind == kind);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim();
            assets = assets.Where(a => a.Name.Contains(search) || (a.Note != null && a.Note.Contains(search)) || (a.Credit != null && a.Credit.Contains(search)));
        }

        var total = await assets.CountAsync(cancellationToken);
        var items = await Rows(assets.OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id)
                .Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize))
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public async Task<SocialStorageUsage> UsageAsync(CancellationToken cancellationToken = default)
    {
        var usage = await db.SocialAssets.AsNoTracking().Where(a => a.DeletedAt == null)
            .GroupBy(_ => 1)
            .Select(g => new { Items = g.Count(), Bytes = g.Sum(a => a.StoredBytes) })
            .SingleOrDefaultAsync(cancellationToken);
        return new SocialStorageUsage(usage?.Items ?? 0, usage?.Bytes ?? 0);
    }

    public async Task<long?> NextToProcessAsync(CancellationToken cancellationToken = default)
        => await db.SocialAssets.AsNoTracking()
            .Where(a => a.Status == SocialAssetStatus.Processing && a.DeletedAt == null)
            .OrderBy(a => a.CreatedAt).ThenBy(a => a.Id)
            .Select(a => (long?)a.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<SocialAsset>> AssetsToClearAsync(
        DateTime keptSince, DateTime failedBefore, long? logoAssetId, int take, CancellationToken cancellationToken = default)
        => await db.SocialAssets
            .Where(a => a.DeletedAt == null && a.Id != logoAssetId
                && ((a.Status == SocialAssetStatus.Ready && a.CreatedAt < keptSince
                        && !db.SocialPostMedia.Any(m => m.AssetId == a.Id && db.SocialPosts.Any(p => p.Id == m.PostId && p.DeletedAt == null
                            && (p.Status == SocialPostStatus.Draft || p.Status == SocialPostStatus.AwaitingApproval
                                || p.Status == SocialPostStatus.Scheduled || p.Status == SocialPostStatus.Publishing
                                || p.PublishedAt >= keptSince))))
                    || (a.Status == SocialAssetStatus.Failed && a.CreatedAt < failedBefore)))
            .OrderBy(a => a.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SocialAsset>> GetAssetsAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default)
        => await db.SocialAssets.AsNoTracking().Where(a => ids.Contains(a.Id)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<long, long>> AssetIdsBySourceAsync(
        SocialAssetSource source, IReadOnlyCollection<long> sourceRefs, CancellationToken cancellationToken = default)
        => (await db.SocialAssets.AsNoTracking()
                .Where(a => a.DeletedAt == null && a.Source == source && a.SourceRef != null && sourceRefs.Contains(a.SourceRef.Value))
                .Select(a => new { Ref = a.SourceRef!.Value, a.Id })
                .ToListAsync(cancellationToken))
            .GroupBy(a => a.Ref)
            .ToDictionary(g => g.Key, g => g.Max(a => a.Id));

    public async Task<IReadOnlyList<long>> ImportedAsync(
        SocialAssetSource source, IReadOnlyCollection<long> sourceRefs, CancellationToken cancellationToken = default)
        => await db.SocialAssets.AsNoTracking()
            .Where(a => a.DeletedAt == null && a.Source == source && a.SourceRef != null && sourceRefs.Contains(a.SourceRef.Value))
            .Select(a => a.SourceRef!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);

    /// <summary>Newest first again: a join doesn't keep the order of the page it was given.</summary>
    private IQueryable<SocialAssetRow> Rows(IQueryable<SocialAsset> assets)
        => from asset in assets
           join user in db.Users.AsNoTracking() on asset.UploadedById equals user.Id
           orderby asset.CreatedAt descending, asset.Id descending
           select new SocialAssetRow(asset, (user.FirstName + " " + user.LastName).Trim());
}
