namespace ID_Indetails.api.Enums;

/// <summary>Where a library item came from. Stored as snake_case.</summary>
public enum SocialAssetSource
{
    /// <summary>Uploaded from someone's device.</summary>
    Upload,

    /// <summary>Brought in from a published website project's pictures.</summary>
    Website,

    /// <summary>Brought in from a Design project's files, by someone who may open them.</summary>
    Project,
}
