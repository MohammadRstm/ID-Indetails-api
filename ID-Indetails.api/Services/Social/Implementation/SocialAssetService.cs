using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Files.Abstraction;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Repositories.Website.Abstraction;
using ID_Indetails.api.Services.Auth.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.ContentStore.Abstraction;
using ID_Indetails.api.Services.Files.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Social.Implementation;

public sealed class SocialAssetService(
    ISocialRepository social,
    IWebsiteRepository website,
    IFileRepository files,
    IFileStorage fileStorage,
    IContentStore store,
    SocialAssetViews views,
    SocialMediaSignal signal,
    ICurrentUser currentUser,
    IPermissionService permissions,
    IUnitOfWork unitOfWork,
    IClock clock,
    IOptions<SocialMediaOptions> options) : ISocialAssetService
{
    private const string NotFound = "Library item not found.";

    public async Task<SocialAssetsResponse> ListAsync(SocialAssetsQuery query, CancellationToken cancellationToken = default)
    {
        var (rows, total) = await social.ListAssetsAsync(
            new SocialAssetFilter(query.Search, query.Source, query.Status, query.Page, query.PageSize), cancellationToken);
        var retentionDays = await views.RetentionDaysAsync(cancellationToken);
        var expiresAt = views.PreviewLinksExpireAt();
        var items = new List<SocialAssetResponse>(rows.Count);
        foreach (var row in rows)
        {
            items.Add(await views.ToResponseAsync(row, retentionDays, expiresAt, cancellationToken));
        }

        var usage = await social.UsageAsync(cancellationToken);
        var canManage = (await permissions.GetAccessAsync(currentUser.Id, cancellationToken)).Has(PermissionCodes.SocialManage);
        return new SocialAssetsResponse(
            items,
            query.Page,
            query.PageSize,
            total,
            new SocialUsageResponse(usage.Items, usage.Bytes),
            store.IsAvailable,
            canManage,
            retentionDays,
            SocialMediaRules.PhotoExtensions,
            SocialMediaRules.MaxPhotoBytes,
            expiresAt);
    }

    public async Task<SocialAssetDetailResponse> GetAsync(long id, CancellationToken cancellationToken = default)
    {
        var row = await social.GetAssetRowAsync(id, cancellationToken) ?? throw new NotFoundException(NotFound);
        var expiresAt = views.PreviewLinksExpireAt();
        var asset = row.Asset;
        var working = asset is { WorkingKey: { } key, WorkingContentType: { } contentType } && store.IsAvailable
            ? await store.GetDownloadUrlAsync(key, FileName(asset, original: false), contentType, inline: true, expiresAt, cancellationToken)
            : null;
        return new SocialAssetDetailResponse(
            await views.ToResponseAsync(row, await views.RetentionDaysAsync(cancellationToken), expiresAt, cancellationToken),
            working,
            asset.WorkingContentType,
            expiresAt);
    }

    public async Task<SocialAssetLinkResponse> LinkAsync(long id, bool original, CancellationToken cancellationToken = default)
    {
        views.RequireStore();
        var asset = await social.GetAssetAsync(id, cancellationToken: cancellationToken) ?? throw new NotFoundException(NotFound);
        var (key, contentType) = original ? (asset.OriginalKey, asset.ContentType) : (asset.WorkingKey, asset.WorkingContentType);
        if (asset.Status != SocialAssetStatus.Ready || key is null || contentType is null)
        {
            throw new BusinessRuleException(
                ErrorCodes.SocialAssetNotReady,
                original && asset.Status == SocialAssetStatus.Ready ? "The original of this item isn't kept." : "This item isn't ready yet.");
        }

        var expiresAt = clock.UtcNow.AddMinutes(options.Value.DownloadLinkMinutes);
        return new SocialAssetLinkResponse(
            await store.GetDownloadUrlAsync(key, FileName(asset, original), contentType, inline: false, expiresAt, cancellationToken), expiresAt);
    }

    public async Task<SocialAssetResponse> UpdateAsync(long id, UpdateSocialAssetRequest request, CancellationToken cancellationToken = default)
    {
        var asset = await social.GetAssetAsync(id, forUpdate: true, cancellationToken) ?? throw new NotFoundException(NotFound);
        asset.Name = request.Name.Trim();
        asset.Note = Tidy(request.Note);
        asset.Credit = Tidy(request.Credit);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await views.ToResponseAsync(id, cancellationToken);
    }

    public async Task DeleteAsync(long id, CancellationToken cancellationToken = default)
    {
        var asset = await social.GetAssetAsync(id, forUpdate: true, cancellationToken) ?? throw new NotFoundException(NotFound);
        var keys = Keys(asset);
        Forget(asset, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await DeleteObjectsAsync(store, keys, cancellationToken);
    }

    public async Task<IReadOnlyList<WebsitePicturesProjectResponse>> WebsitePicturesAsync(CancellationToken cancellationToken = default)
    {
        var projects = await website.ProjectsAsync(publishedOnly: true, cancellationToken);
        var pictures = projects.ToDictionary(p => p.Id, WebsitePictures);
        var imported = (await social.ImportedAsync(
            SocialAssetSource.Website, pictures.Values.SelectMany(p => p).Select(p => p.FileId).Distinct().ToList(), cancellationToken)).ToHashSet();
        return projects
            .Select(p => new WebsitePicturesProjectResponse(
                p.Id, p.Title, pictures[p.Id].Select(x => new WebsitePictureResponse(x.FileId, x.Kind, x.Alt, imported.Contains(x.FileId))).ToList()))
            .Where(p => p.Pictures.Count > 0)
            .ToList();
    }

    public async Task<IReadOnlyList<SocialAssetResponse>> ImportWebsitePicturesAsync(
        ImportWebsitePicturesRequest request, CancellationToken cancellationToken = default)
    {
        views.RequireStore();
        var wanted = request.FileIds.Distinct().ToList();
        // only what the website already shows the public: a draft project's pictures aren't social media's to take
        var offered = (await website.ProjectsAsync(publishedOnly: true, cancellationToken))
            .SelectMany(p => WebsitePictures(p).Select(x => (Picture: x, Project: p)))
            .GroupBy(x => x.Picture.FileId)
            .ToDictionary(g => g.Key, g => g.First());
        if (wanted.Any(id => !offered.ContainsKey(id)))
        {
            throw new RequestValidationException(
                ErrorCodes.ValidationFailed, "fileIds", "Only pictures of published website projects can be brought in.");
        }

        var already = (await social.ImportedAsync(SocialAssetSource.Website, wanted, cancellationToken)).ToHashSet();
        var now = clock.UtcNow;
        var added = new List<SocialAsset>();
        foreach (var fileId in wanted.Where(id => !already.Contains(id)))
        {
            var file = await files.GetAsync(fileId, cancellationToken);
            if (file is null || !fileStorage.Exists(file.StorageKey))
            {
                continue;
            }

            var key = SocialMediaRules.NewOriginalKey();
            await using (var content = fileStorage.OpenRead(file.StorageKey))
            {
                await store.PutAsync(key, content, file.MimeType, cancellationToken);
            }

            var (picture, project) = offered[fileId];
            var asset = new SocialAsset
            {
                Kind = SocialAssetKind.Photo,
                Status = SocialAssetStatus.Processing,
                Source = SocialAssetSource.Website,
                SourceRef = fileId,
                Name = Name(project.Title, picture.Kind),
                ContentType = file.MimeType,
                OriginalBytes = file.SizeBytes,
                StoredBytes = file.SizeBytes,
                OriginalKey = key,
                Note = Tidy(picture.Alt),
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

    /// <summary>Every key an item holds in storage.</summary>
    public static IReadOnlyList<string> Keys(SocialAsset asset)
        => new[] { asset.OriginalKey, asset.WorkingKey, asset.ThumbKey }.Where(k => k is not null).Select(k => k!).ToList();

    /// <summary>Marks an item removed with nothing left in storage. Its objects are deleted once this is saved.</summary>
    public static void Forget(SocialAsset asset, DateTime now)
    {
        asset.OriginalKey = null;
        asset.WorkingKey = null;
        asset.ThumbKey = null;
        asset.StoredBytes = 0;
        asset.FilesDeletedAt = now;
        asset.DeletedAt = now;
    }

    public static async Task DeleteObjectsAsync(IContentStore store, IEnumerable<string> keys, CancellationToken cancellationToken)
    {
        if (!store.IsAvailable)
        {
            return;
        }

        foreach (var key in keys)
        {
            await store.DeleteAsync(key, cancellationToken);
        }
    }

    private sealed record WebsitePicture(long FileId, string Kind, string? Alt);

    /// <summary>A website project's pictures, each once, in the order the website shows them.</summary>
    private static List<WebsitePicture> WebsitePictures(WebsiteProject project)
    {
        var pictures = new List<WebsitePicture>();
        if (project.ThumbnailFileId is { } card)
        {
            pictures.Add(new(card, "card", null));
        }

        if (project.HeroFileId is { } page)
        {
            pictures.Add(new(page, "page", project.HeroAlt));
        }

        pictures.AddRange(project.Images.OrderBy(i => i.Concept).ThenBy(i => i.Position)
            .Select(i => new WebsitePicture(i.FileId, i.Concept ? "concept" : "gallery", i.Alt)));
        return pictures.DistinctBy(p => p.FileId).ToList();
    }

    private static string Name(string projectTitle, string kind)
    {
        var name = $"{projectTitle} ({kind} picture)";
        return name.Length <= SocialMediaRules.MaxNameLength ? name : name[..SocialMediaRules.MaxNameLength];
    }

    private static string FileName(SocialAsset asset, bool original)
        => $"{asset.Name}.{Extension(original ? asset.ContentType : asset.WorkingContentType)}";

    private static string Extension(string? contentType) => contentType switch
    {
        "image/png" => "png",
        "image/webp" => "webp",
        _ => "jpg",
    };

    private static string? Tidy(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
