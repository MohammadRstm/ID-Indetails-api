using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Portal;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.ContentStore.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// A file's way into the library, the same way a project file travels (docs/content-storage.md): the row is written
/// first, the browser sends the parts straight to the content store, and completing joins them, checks what arrived
/// against the file's name and announced size, and adds the item for the worker to prepare. The parts' sizes follow
/// <see cref="PortalContentRules"/>.
/// </summary>
public sealed class SocialUploadService(
    ISocialRepository social,
    IContentStore store,
    SocialAssetViews views,
    SocialMediaSignal signal,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork,
    IClock clock,
    IOptions<SocialMediaOptions> options) : ISocialUploadService
{
    private const string UploadNotFound = "Upload not found.";

    /// <summary>Completing or cancelling one upload happens one request at a time (the API runs as one process).</summary>
    private static readonly SemaphoreSlim[] Gates = Enumerable.Range(0, 32).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    public async Task<SocialUploadStartedResponse> StartAsync(StartSocialUploadRequest request, CancellationToken cancellationToken = default)
    {
        views.RequireStore();
        var name = PortalContentRules.SafeName(request.FileName);
        SocialMediaRules.CheckUpload(name, request.Size, options.Value.MaxVideoBytes).ThrowIfDenied();
        var type = SocialMediaRules.TypeOf(name)!;

        var now = clock.UtcNow;
        var existing = await social.FindUploadAsync(currentUser.Id, request.ClientToken, cancellationToken);
        if (existing is not null)
        {
            return await StartedAgainAsync(existing, now, cancellationToken);
        }

        // written before anything reaches the store, so the clean-up can always find the key
        var upload = new SocialUpload
        {
            ClientToken = request.ClientToken,
            StorageKey = SocialMediaRules.NewOriginalKey(),
            FileName = name,
            SizeBytes = request.Size,
            Status = PortalUploadStatus.Uploading,
            CreatedById = currentUser.Id,
            CreatedAt = now,
            LastActivityAt = now,
        };
        social.AddUpload(upload);
        if (!await unitOfWork.TrySaveChangesAsync(cancellationToken))
        {
            // the same file started by another request at the same moment
            var other = await social.FindUploadAsync(currentUser.Id, request.ClientToken, cancellationToken) ?? throw Ended();
            return await StartedAgainAsync(other, now, cancellationToken);
        }

        try
        {
            upload.StoreUploadId = await store.StartUploadAsync(upload.StorageKey, type.ContentType, cancellationToken);
        }
        catch
        {
            // nothing reached the store: the row has nothing to clean up
            social.RemoveUpload(upload);
            await unitOfWork.SaveChangesAsync(CancellationToken.None);
            throw;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Started(upload);
    }

    public async Task<SocialPartLinksResponse> PartLinksAsync(long uploadId, SocialPartLinksRequest request, CancellationToken cancellationToken = default)
    {
        views.RequireStore();
        var upload = await OwnUploadAsync(uploadId, cancellationToken);
        if (upload.Status != PortalUploadStatus.Uploading)
        {
            throw Ended();
        }

        var partSize = PortalContentRules.PartSizeFor(upload.SizeBytes);
        var count = PortalContentRules.PartCountFor(upload.SizeBytes, partSize);
        if (request.PartNumbers.Any(n => n > count))
        {
            throw new RequestValidationException(ErrorCodes.ValidationFailed, "partNumbers", $"This upload has {count} parts.");
        }

        var now = clock.UtcNow;
        var expiresAt = now.AddMinutes(options.Value.PartLinkMinutes);
        var links = new List<SocialPartLinkResponse>();
        foreach (var number in request.PartNumbers.Distinct().Order())
        {
            links.Add(new(number, await store.GetPartUploadUrlAsync(upload.StorageKey, upload.StoreUploadId, number, expiresAt, cancellationToken)));
        }

        upload.LastActivityAt = now;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new SocialPartLinksResponse(links, expiresAt);
    }

    public async Task<SocialAssetResponse> CompleteAsync(long uploadId, CancellationToken cancellationToken = default)
    {
        views.RequireStore();
        var gate = Gates[uploadId % Gates.Length];
        await gate.WaitAsync(cancellationToken);
        try
        {
            // read only now, so a repeat that waited sees what the completion before it did
            var upload = await OwnUploadAsync(uploadId, cancellationToken);
            if (upload is { Status: PortalUploadStatus.Completed, AssetId: { } done })
            {
                return await views.ToResponseAsync(done, cancellationToken);
            }

            if (upload.Status != PortalUploadStatus.Uploading)
            {
                throw Ended();
            }

            var type = SocialMediaRules.TypeOf(upload.FileName)!;
            var storedSize = await JoinPartsAsync(upload, cancellationToken);
            if (storedSize != upload.SizeBytes)
            {
                await RejectAsync(upload, "The file that arrived isn't the size that was announced. Add it again.", cancellationToken);
            }

            var header = await store.ReadStartAsync(upload.StorageKey, PortalContentRules.HeaderLength, cancellationToken);
            if (!PortalContentRules.MatchesContent(type, header))
            {
                await RejectAsync(upload, $"This isn't a real .{type.Extension} file, so it was refused.", cancellationToken);
            }

            var now = clock.UtcNow;
            var asset = new SocialAsset
            {
                Kind = SocialMediaRules.KindOf(type) ?? SocialAssetKind.Photo,
                Status = SocialAssetStatus.Processing,
                Source = SocialAssetSource.Upload,
                Name = SocialMediaRules.NameOf(upload.FileName),
                ContentType = type.ContentType,
                OriginalBytes = storedSize,
                StoredBytes = storedSize,
                OriginalKey = upload.StorageKey,
                UploadedById = upload.CreatedById,
                CreatedAt = now,
            };
            await using (var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken))
            {
                social.AddAsset(asset);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                upload.Status = PortalUploadStatus.Completed;
                upload.AssetId = asset.Id;
                upload.LastActivityAt = now;
                await unitOfWork.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            signal.Wake();
            return await views.ToResponseAsync(asset.Id, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task CancelAsync(long uploadId, CancellationToken cancellationToken = default)
    {
        var gate = Gates[uploadId % Gates.Length];
        await gate.WaitAsync(cancellationToken);
        try
        {
            var upload = await OwnUploadAsync(uploadId, cancellationToken);
            if (upload.Status != PortalUploadStatus.Uploading)
            {
                return;
            }

            upload.Status = PortalUploadStatus.Cancelled;
            upload.LastActivityAt = clock.UtcNow;
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await RemoveFromStoreAsync(store, upload, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Frees an upload's parts and deletes whatever was joined of it. For an upload that never became a library item.</summary>
    public static async Task RemoveFromStoreAsync(IContentStore store, SocialUpload upload, CancellationToken cancellationToken)
    {
        if (!store.IsAvailable)
        {
            return;
        }

        if (upload.StoreUploadId.Length > 0)
        {
            await store.AbortUploadAsync(upload.StorageKey, upload.StoreUploadId, cancellationToken);
        }

        await store.DeleteAsync(upload.StorageKey, cancellationToken);
    }

    private async Task<SocialUploadStartedResponse> StartedAgainAsync(SocialUpload upload, DateTime now, CancellationToken cancellationToken)
    {
        if (upload.Status is not (PortalUploadStatus.Uploading or PortalUploadStatus.Completed) || upload.StoreUploadId.Length == 0)
        {
            throw Ended();
        }

        upload.LastActivityAt = now;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Started(upload);
    }

    /// <summary>Only the person who started an upload can carry it on, complete or cancel it.</summary>
    private async Task<SocialUpload> OwnUploadAsync(long uploadId, CancellationToken cancellationToken)
    {
        var upload = await social.GetUploadAsync(uploadId, cancellationToken);
        return upload is not null && upload.CreatedById == currentUser.Id ? upload : throw new NotFoundException(UploadNotFound);
    }

    /// <summary>
    /// Joins the parts into the object, unless an earlier attempt already did (the store then has no such upload but
    /// has the object), and returns the object's size as the store reports it.
    /// </summary>
    private async Task<long> JoinPartsAsync(SocialUpload upload, CancellationToken cancellationToken)
    {
        var parts = await store.ListPartsAsync(upload.StorageKey, upload.StoreUploadId, cancellationToken);
        if (parts is not null)
        {
            var partSize = PortalContentRules.PartSizeFor(upload.SizeBytes);
            var count = PortalContentRules.PartCountFor(upload.SizeBytes, partSize);
            var missing = PortalContentRules.PartsNotReceived(parts.Select(p => (p.PartNumber, p.Size)), upload.SizeBytes, partSize);
            if (missing.Count > 0)
            {
                throw new ConflictException(
                    ErrorCodes.SocialUploadIncomplete,
                    $"{missing.Count} of {count} parts haven't fully arrived. Send them again, then complete the upload.");
            }

            await store.CompleteUploadAsync(
                upload.StorageKey, upload.StoreUploadId, parts.Where(p => p.PartNumber <= count).OrderBy(p => p.PartNumber).ToList(), cancellationToken);
        }

        var size = await store.GetSizeAsync(upload.StorageKey, cancellationToken);
        if (size is null)
        {
            // the store no longer has the upload (it gives up on unfinished ones after a while)
            upload.Status = PortalUploadStatus.Expired;
            await unitOfWork.SaveChangesAsync(cancellationToken);
            throw Ended();
        }

        return size.Value;
    }

    /// <summary>Refuses what arrived: the object is deleted, the upload marked refused, and the uploader told why.</summary>
    private async Task RejectAsync(SocialUpload upload, string message, CancellationToken cancellationToken)
    {
        await store.DeleteAsync(upload.StorageKey, cancellationToken);
        upload.Status = PortalUploadStatus.Rejected;
        upload.LastActivityAt = clock.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        throw new RequestValidationException(ErrorCodes.SocialFileContentMismatch, "file", message);
    }

    private static SocialUploadStartedResponse Started(SocialUpload upload)
    {
        var partSize = PortalContentRules.PartSizeFor(upload.SizeBytes);
        return new SocialUploadStartedResponse(upload.Id, partSize, PortalContentRules.PartCountFor(upload.SizeBytes, partSize));
    }

    private static ConflictException Ended()
        => new(ErrorCodes.SocialUploadEnded, "This upload was cancelled, refused or has expired. Add the file again.");
}
