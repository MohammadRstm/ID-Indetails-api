using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Business.Portal;
using ID_Indetails.api.Constants;

namespace ID_Indetails.api.Business.Social;

/// <summary>
/// The rules of the social media library (docs/social-media.md, "The library"):
/// <list type="bullet">
/// <item>It takes pictures: JPEG, PNG and WebP, up to 64 MB. What a file is comes from its extension, checked against
/// its first bytes once it has arrived, as for project files. Videos come with their own phase.</item>
/// <item>A library item's files leave storage once it has gone unused for the days media is kept.</item>
/// </list>
/// </summary>
public static class SocialMediaRules
{
    public const long MaxPhotoBytes = 64L * 1024 * 1024;

    public const int MaxNameLength = 200;
    public const int MaxNoteLength = 500;
    public const int MaxCreditLength = 150;

    /// <summary>How many website pictures one request brings in.</summary>
    public const int MaxImport = 50;

    public const string KeyPrefix = "social/";

    public static readonly IReadOnlyList<string> PhotoExtensions = ["jpg", "jpeg", "png", "webp"];

    public const string UnreadableNote = "This picture couldn't be read. Save it as a JPEG or PNG and add it again.";

    /// <summary>The file's type when the library takes it; null otherwise.</summary>
    public static PortalContentRules.FileType? TypeOf(string fileName)
        => PortalContentRules.TypeOf(fileName) is { } type && PhotoExtensions.Contains(type.Extension) ? type : null;

    public static RuleDenial? CheckUpload(string fileName, long size)
        => TypeOf(fileName) is null
            ? RuleDenial.Invalid(
                ErrorCodes.SocialFileTypeNotAllowed, "fileName", "The library takes pictures: JPEG, PNG or WebP. Save an iPhone HEIC photo as JPEG first.")
            : size > MaxPhotoBytes
                ? RuleDenial.Invalid(ErrorCodes.SocialFileTooLarge, "size", "A picture can be at most 64 MB.")
                : null;

    /// <summary>Server-generated, never from the file name: where an arriving file is kept as the original.</summary>
    public static string NewOriginalKey() => $"{KeyPrefix}originals/{Guid.NewGuid():N}";

    public static string WorkingKey(long assetId, string extension) => $"{KeyPrefix}assets/{assetId}/working.{extension}";

    public static string ThumbKey(long assetId) => $"{KeyPrefix}assets/{assetId}/thumb.webp";

    /// <summary>
    /// The day an item's files leave storage: <paramref name="retentionDays"/> after the last post using it went out,
    /// or after it arrived when no post has (the later of the two, in the company's time zone).
    /// </summary>
    public static DateOnly DeletesOn(DateOnly createdOn, DateOnly? lastPublishedOn, int retentionDays)
        => (lastPublishedOn > createdOn ? lastPublishedOn.Value : createdOn).AddDays(retentionDays);

    /// <summary>The name a file is listed under: its own without the extension, tidied, at most <see cref="MaxNameLength"/>.</summary>
    public static string NameOf(string fileName)
    {
        var title = PortalContentRules.DefaultTitle(fileName);
        return title.Length <= MaxNameLength ? title : title[..MaxNameLength];
    }
}
