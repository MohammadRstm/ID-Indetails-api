using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// The social media library: the pictures posts are made from. Reading needs any of the area's permissions; adding,
/// changing and removing need <c>social:manage</c>. A file is sent by the browser straight to the content store, in
/// parts, on signed links. See docs/social-media.md, "The library".
/// </summary>
[ApiController]
[Route("api/social/assets")]
public sealed class SocialAssetsController(
    ISocialAssetService assets, ISocialUploadService uploads, ISocialProjectPicturesService projectPictures) : ControllerBase
{
    [HttpGet]
    [HasAnyPermission(PermissionCodes.SocialView, PermissionCodes.SocialManage, PermissionCodes.SocialPublish)]
    public Task<SocialAssetsResponse> List([FromQuery] SocialAssetsQuery query, CancellationToken cancellationToken)
        => assets.ListAsync(query, cancellationToken);

    [HttpGet("{id:long}")]
    [HasAnyPermission(PermissionCodes.SocialView, PermissionCodes.SocialManage, PermissionCodes.SocialPublish)]
    public Task<SocialAssetDetailResponse> Get(long id, CancellationToken cancellationToken) => assets.GetAsync(id, cancellationToken);

    /// <summary>A link that downloads the working copy, or the original with <c>original=true</c> while it is kept.</summary>
    [HttpGet("{id:long}/link")]
    [HasAnyPermission(PermissionCodes.SocialView, PermissionCodes.SocialManage, PermissionCodes.SocialPublish)]
    public Task<SocialAssetLinkResponse> Link(long id, [FromQuery] bool original, CancellationToken cancellationToken)
        => assets.LinkAsync(id, original, cancellationToken);

    [HttpPut("{id:long}")]
    [HasPermission(PermissionCodes.SocialManage)]
    public Task<SocialAssetResponse> Update(long id, UpdateSocialAssetRequest request, CancellationToken cancellationToken)
        => assets.UpdateAsync(id, request, cancellationToken);

    [HttpDelete("{id:long}")]
    [HasPermission(PermissionCodes.SocialManage)]
    public async Task<IActionResult> Delete(long id, CancellationToken cancellationToken)
    {
        await assets.DeleteAsync(id, cancellationToken);
        return NoContent();
    }

    [HttpPost("uploads")]
    [HasPermission(PermissionCodes.SocialManage)]
    public async Task<ActionResult<SocialUploadStartedResponse>> StartUpload(StartSocialUploadRequest request, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await uploads.StartAsync(request, cancellationToken));

    [HttpPost("uploads/{uploadId:long}/parts")]
    [HasPermission(PermissionCodes.SocialManage)]
    public Task<SocialPartLinksResponse> PartLinks(long uploadId, SocialPartLinksRequest request, CancellationToken cancellationToken)
        => uploads.PartLinksAsync(uploadId, request, cancellationToken);

    [HttpPost("uploads/{uploadId:long}/complete")]
    [HasPermission(PermissionCodes.SocialManage)]
    public Task<SocialAssetResponse> CompleteUpload(long uploadId, CancellationToken cancellationToken)
        => uploads.CompleteAsync(uploadId, cancellationToken);

    [HttpDelete("uploads/{uploadId:long}")]
    [HasPermission(PermissionCodes.SocialManage)]
    public async Task<IActionResult> CancelUpload(long uploadId, CancellationToken cancellationToken)
    {
        await uploads.CancelAsync(uploadId, cancellationToken);
        return NoContent();
    }

    /// <summary>The pictures of the published website projects, to bring into the library.</summary>
    [HttpGet("website-pictures")]
    [HasPermission(PermissionCodes.SocialManage)]
    public Task<IReadOnlyList<WebsitePicturesProjectResponse>> WebsitePictures(CancellationToken cancellationToken)
        => assets.WebsitePicturesAsync(cancellationToken);

    /// <summary>The pictures among a Design project's files, for someone who may open that project's files.</summary>
    [HttpGet("project-pictures/{projectId:long}")]
    [HasPermission(PermissionCodes.SocialManage)]
    public Task<ProjectPicturesResponse> ProjectPictures(long projectId, CancellationToken cancellationToken)
        => projectPictures.ListAsync(projectId, cancellationToken);

    [HttpPost("project-pictures/import")]
    [HasPermission(PermissionCodes.SocialManage)]
    public Task<IReadOnlyList<SocialAssetResponse>> ImportProjectPictures(ImportProjectPicturesRequest request, CancellationToken cancellationToken)
        => projectPictures.ImportAsync(request, cancellationToken);

    [HttpPost("website-pictures/import")]
    [HasPermission(PermissionCodes.SocialManage)]
    public Task<IReadOnlyList<SocialAssetResponse>> ImportWebsitePictures(ImportWebsitePicturesRequest request, CancellationToken cancellationToken)
        => assets.ImportWebsitePicturesAsync(request, cancellationToken);
}
