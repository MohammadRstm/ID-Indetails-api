using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Models;

/// <summary>
/// A picture or a video in the social media library. Its bytes live in the content store under up to three
/// keys: the original as it arrived (only while originals are kept), a working copy small enough to edit in any
/// browser, and a thumbnail. Each key is emptied when its object is deleted.
/// </summary>
public class SocialAsset
{
    public long Id { get; set; }

    public SocialAssetKind Kind { get; set; }

    public SocialAssetStatus Status { get; set; }

    /// <summary>Why it failed, in words safe to show.</summary>
    public string? FailureNote { get; set; }

    public SocialAssetSource Source { get; set; }

    /// <summary>What it was brought in from: for a website picture, its file's id. Null for an upload.</summary>
    public long? SourceRef { get; set; }

    /// <summary>The system project it was brought in from, for an item whose source is a project's files.</summary>
    public long? ProjectId { get; set; }

    /// <summary>The name shown: the file's, or one given in the library.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>What the original is, from its first bytes.</summary>
    public string ContentType { get; set; } = string.Empty;

    /// <summary>The original's size as it arrived, kept even after the original is gone.</summary>
    public long OriginalBytes { get; set; }

    /// <summary>The bytes it holds in storage now: the original (while kept), the working copy and the thumbnail.</summary>
    public long StoredBytes { get; set; }

    /// <summary>The original's size in pixels, upright. Null until it has been read.</summary>
    public int? Width { get; set; }

    public int? Height { get; set; }

    /// <summary>A video's length in milliseconds. Null for a picture, and until a video has been read.</summary>
    public int? DurationMs { get; set; }

    public string? OriginalKey { get; set; }

    public string? WorkingKey { get; set; }

    /// <summary>JPEG, or PNG for a picture with transparency; MP4 for a video.</summary>
    public string? WorkingContentType { get; set; }

    public string? ThumbKey { get; set; }

    /// <summary>A note for the team: what it shows, where it is from.</summary>
    public string? Note { get; set; }

    /// <summary>Who to credit when it is posted: the photographer or studio.</summary>
    public string? Credit { get; set; }

    public long UploadedById { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>When the clean-up deleted its files from storage, having gone unused past the days media is kept.</summary>
    public DateTime? FilesDeletedAt { get; set; }

    /// <summary>Removed from the library, by someone or by the clean-up.</summary>
    public DateTime? DeletedAt { get; set; }
}
