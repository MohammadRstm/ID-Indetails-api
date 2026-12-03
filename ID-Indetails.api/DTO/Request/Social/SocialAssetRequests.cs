using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Request.Social;

/// <summary>The library's list: a page of it, newest first, narrowed by words in the name, note or credit.</summary>
public sealed record SocialAssetsQuery
{
    public string? Search { get; init; }

    public SocialAssetSource? Source { get; init; }

    public SocialAssetStatus? Status { get; init; }

    /// <summary>Pictures only, or videos only.</summary>
    public SocialAssetKind? Kind { get; init; }

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 60;
}

/// <summary>Starts sending one file to the library.</summary>
public sealed record StartSocialUploadRequest
{
    /// <summary>A UUID the browser makes for this file, so starting it twice gives the same upload.</summary>
    public string ClientToken { get; init; } = string.Empty;

    public string FileName { get; init; } = string.Empty;

    /// <summary>The file's size in bytes.</summary>
    public long Size { get; init; }
}

/// <summary>Asks for links to send these parts of an upload.</summary>
public sealed record SocialPartLinksRequest
{
    public IReadOnlyList<int> PartNumbers { get; init; } = [];
}

/// <summary>What the team notes about a library item. All three each time; empty clears the note or the credit.</summary>
public sealed record UpdateSocialAssetRequest
{
    public string Name { get; init; } = string.Empty;

    public string? Note { get; init; }

    public string? Credit { get; init; }
}

/// <summary>Brings pictures of published website projects into the library, by their file ids.</summary>
public sealed record ImportWebsitePicturesRequest
{
    public IReadOnlyList<long> FileIds { get; init; } = [];
}

/// <summary>Brings pictures among a Design project's files into the library.</summary>
public sealed record ImportProjectPicturesRequest
{
    public long ProjectId { get; init; }

    /// <summary>The project files to bring in: JPEG, PNG or WebP pictures, up to 30 at a time.</summary>
    public IReadOnlyList<long> ItemIds { get; init; } = [];
}
