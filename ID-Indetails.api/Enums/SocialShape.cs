namespace ID_Indetails.api.Enums;

/// <summary>The shape a picture is made ready in. Stored as snake_case.</summary>
public enum SocialShape
{
    /// <summary>For a feed post: between 4:5 and 1.91:1, as Instagram takes.</summary>
    Feed,

    /// <summary>For a story or a reel: 9:16.</summary>
    Vertical,
}
