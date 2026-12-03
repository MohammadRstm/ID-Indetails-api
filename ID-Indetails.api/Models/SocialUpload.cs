using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Models;

/// <summary>
/// One file on its way to the social media library. Like <see cref="PortalUpload"/>, the row is written before any
/// bytes are sent, so every object in the store is known here and the cleanup can always find an abandoned one.
/// </summary>
public class SocialUpload
{
    public long Id { get; set; }

    /// <summary>Made by the browser for each file, so starting the same upload twice gives the same row.</summary>
    public string ClientToken { get; set; } = string.Empty;

    /// <summary>Server-generated, never derived from the file name. The library item keeps it as its original.</summary>
    public string StorageKey { get; set; } = string.Empty;

    /// <summary>The store's id for the multipart upload.</summary>
    public string StoreUploadId { get; set; } = string.Empty;

    public string FileName { get; set; } = string.Empty;

    /// <summary>The size the browser declared, in bytes; completing checks the stored object against it.</summary>
    public long SizeBytes { get; set; }

    public PortalUploadStatus Status { get; set; }

    /// <summary>The library item it became, once completed.</summary>
    public long? AssetId { get; set; }

    public long CreatedById { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>Moves on with every request for the upload; a day without any makes it abandoned.</summary>
    public DateTime LastActivityAt { get; set; }
}
