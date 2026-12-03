using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.ContentStore.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// The library's upkeep (docs/social-media.md, "Clean-up"). An item's row is changed and saved before its objects are
/// deleted, so a failure half way leaves an object nothing points at rather than an item whose file is gone.
/// </summary>
public sealed class SocialMediaMaintenance(
    ISocialRepository social,
    IContentStore store,
    IUnitOfWork unitOfWork,
    IClock clock,
    IOptions<SocialMediaOptions> options) : ISocialMediaMaintenance
{
    /// <summary>How long an upload's row stays once it ended, and a failed item stays listed, so its uploader still sees why.</summary>
    private static readonly TimeSpan KeepEnded = TimeSpan.FromDays(1);

    private const int Batch = 200;

    public async Task<int> CleanUpAsync(CancellationToken cancellationToken = default)
    {
        if (!store.IsAvailable)
        {
            return 0;
        }

        var now = clock.UtcNow;
        var uploads = await social.UploadsToClearAsync(now.AddHours(-options.Value.UploadInactivityHours), now - KeepEnded, Batch, cancellationToken);
        foreach (var upload in uploads)
        {
            // a completed upload's object is its library item's original now
            if (upload.Status != PortalUploadStatus.Completed)
            {
                await SocialUploadService.RemoveFromStoreAsync(store, upload, cancellationToken);
            }

            social.RemoveUpload(upload);
        }

        var retentionDays = (await social.GetSettingsAsync(cancellationToken: cancellationToken))?.RetentionDays ?? SocialSettings.DefaultRetentionDays;
        var assets = await social.AssetsToClearAsync(now.AddDays(-retentionDays), now - KeepEnded, Batch, cancellationToken);
        var keys = assets.SelectMany(SocialAssetService.Keys).ToList();
        foreach (var asset in assets)
        {
            SocialAssetService.Forget(asset, now);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await SocialAssetService.DeleteObjectsAsync(store, keys, cancellationToken);
        return uploads.Count + assets.Count;
    }
}
