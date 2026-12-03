namespace ID_Indetails.api.Enums;

/// <summary>How a post's video stands for a reel or a story. Worked out, never stored.</summary>
public enum SocialVideoState
{
    /// <summary>It is 9:16 and nobody cut it: the library's copy goes out.</summary>
    AsIs,

    /// <summary>It isn't 9:16 and nobody cut it: it is set whole on a black ground when the post is sent.</summary>
    ToFit,

    /// <summary>Its file is being made.</summary>
    Processing,

    Ready,

    /// <summary>Its file couldn't be made.</summary>
    Failed,
}
