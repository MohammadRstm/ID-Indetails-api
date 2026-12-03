namespace ID_Indetails.api.Enums;

/// <summary>Where a library item stands. Stored as snake_case.</summary>
public enum SocialAssetStatus
{
    /// <summary>It arrived; its working copy and thumbnail are still being made.</summary>
    Processing,

    /// <summary>It can be used in posts.</summary>
    Ready,

    /// <summary>It couldn't be read; its note says why. Nothing of it is kept in storage.</summary>
    Failed,
}
