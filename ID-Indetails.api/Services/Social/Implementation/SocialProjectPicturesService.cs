using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Portal;
using ID_Indetails.api.Business.Social;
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
using ID_Indetails.api.Services.Portal.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// Brings a Design project's pictures into the library (docs/social-media.md, "Project pictures"). A project's files
/// are read through the project files service itself, so only someone who may open them there can take them from
/// here; anyone else is refused exactly as that page would refuse them.
/// </summary>
public sealed class SocialProjectPicturesService(
    IPortalContentService projectFiles,
    ISocialAssetService library,
    ISocialRepository social,
    IContentStore store,
    SocialAssetViews views,
    SocialMediaSignal signal,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork,
    IClock clock) : ISocialProjectPicturesService
{
    public async Task<ProjectPicturesResponse> ListAsync(long projectId, CancellationToken cancellationToken = default)
    {
        var files = (await projectFiles.GetAsync(projectId, cancellationToken)).Items.Where(i => !i.Removed).ToList();
        var pictures = files.Where(i => IsPicture(i.File.Name, i.File.StoredBytes)).ToList();
        var imported = (await social.ImportedAsync(SocialAssetSource.Project, pictures.Select(p => p.Id).ToList(), cancellationToken)).ToHashSet();
        return new ProjectPicturesResponse(
            projectId,
            pictures.Select(p => new ProjectPictureResponse(p.Id, p.Title, p.File.Name, p.File.StoredBytes, p.PreviewUrl, imported.Contains(p.Id))).ToList(),
            files.Count - pictures.Count);
    }

    public async Task<IReadOnlyList<SocialAssetResponse>> ImportAsync(ImportProjectPicturesRequest request, CancellationToken cancellationToken = default)
    {
        views.RequireStore();
        var wanted = request.ItemIds.Distinct().ToList();
        var already = (await social.ImportedAsync(SocialAssetSource.Project, wanted, cancellationToken)).ToHashSet();
        var now = clock.UtcNow;
        var added = new List<SocialAsset>();
        foreach (var itemId in wanted.Where(id => !already.Contains(id)))
        {
            // refuses a project the caller can't open, and a file that isn't that project's
            var file = await projectFiles.ReadAsync(request.ProjectId, itemId, SocialMediaRules.MaxPhotoBytes, cancellationToken);
            var type = SocialMediaRules.TypeOf(file.FileName);
            if (type is null || SocialMediaRules.KindOf(type) != SocialAssetKind.Photo || file.Data is null || !PortalContentRules.MatchesContent(type, file.Data.AsSpan(0, Math.Min(file.Data.Length, PortalContentRules.HeaderLength)).ToArray()))
            {
                throw new RequestValidationException(
                    ErrorCodes.ValidationFailed, "itemIds", $"{file.Title} can't be brought in: the library takes JPEG, PNG and WebP pictures of up to 64 MB.");
            }

            var key = SocialMediaRules.NewOriginalKey();
            await store.PutAsync(key, new MemoryStream(file.Data), type.ContentType, cancellationToken);
            var asset = new SocialAsset
            {
                Kind = SocialAssetKind.Photo,
                Status = SocialAssetStatus.Processing,
                Source = SocialAssetSource.Project,
                SourceRef = itemId,
                ProjectId = request.ProjectId,
                Name = SocialMediaRules.NameOf(file.Title.Length > 0 ? file.Title : file.FileName),
                ContentType = type.ContentType,
                OriginalBytes = file.Data.Length,
                StoredBytes = file.Data.Length,
                OriginalKey = key,
                UploadedById = currentUser.Id,
                CreatedAt = now,
            };
            social.AddAsset(asset);
            added.Add(asset);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        signal.Wake();

        var responses = new List<SocialAssetResponse>(added.Count);
        foreach (var asset in added)
        {
            responses.Add(await views.ToResponseAsync(asset.Id, cancellationToken));
        }

        return responses;
    }

    public async Task<IReadOnlyList<long?>> EnsureInLibraryAsync(
        IReadOnlyList<SocialPictureSource> pictures, long? projectId, CancellationToken cancellationToken = default)
    {
        var fileIds = pictures.Where(p => p.AssetId is null && p.WebsiteFileId is not null).Select(p => p.WebsiteFileId!.Value).Distinct().ToList();
        var itemIds = pictures.Where(p => p.AssetId is null && p.WebsiteFileId is null && p.ProjectItemId is not null)
            .Select(p => p.ProjectItemId!.Value).Distinct().ToList();
        if (fileIds.Count > 0)
        {
            await library.ImportWebsitePicturesAsync(new ImportWebsitePicturesRequest { FileIds = fileIds }, cancellationToken);
        }

        if (itemIds.Count > 0)
        {
            var from = projectId ?? throw new RequestValidationException(ErrorCodes.ValidationFailed, "projectId", "Say which project the files are in.");
            await ImportAsync(new ImportProjectPicturesRequest { ProjectId = from, ItemIds = itemIds }, cancellationToken);
        }

        var fromWebsite = await social.AssetIdsBySourceAsync(SocialAssetSource.Website, fileIds, cancellationToken);
        var fromProject = await social.AssetIdsBySourceAsync(SocialAssetSource.Project, itemIds, cancellationToken);
        return pictures
            .Select(p => p.AssetId
                ?? (p.WebsiteFileId is { } fileId ? Found(fromWebsite, fileId) : Found(fromProject, p.ProjectItemId ?? 0)))
            .ToList();

        static long? Found(IReadOnlyDictionary<long, long> assets, long source) => assets.TryGetValue(source, out var id) ? id : null;
    }

    private static bool IsPicture(string fileName, long size) => SocialMediaRules.TypeOf(fileName) is { } type && SocialMediaRules.KindOf(type) == SocialAssetKind.Photo && size <= SocialMediaRules.MaxPhotoBytes;
}
