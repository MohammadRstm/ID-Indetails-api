namespace ID_Indetails.api.Enums;

/// <summary>Where one platform's copy of a post stands. Stored as snake_case.</summary>
public enum SocialTargetStatus
{
    /// <summary>Not sent yet.</summary>
    Pending,

    /// <summary>Claimed by the publishing job, which is sending it.</summary>
    Publishing,

    Published,

    /// <summary>The platform refused it, or it couldn't be prepared; its error says why.</summary>
    Failed,

    /// <summary>
    /// The last step was sent and no answer came back, so it may or may not be out. It is never sent again on its own:
    /// someone looks at the platform and says which.
    /// </summary>
    Unknown,

    /// <summary>Its time passed while the server was down, so it wasn't sent late.</summary>
    Missed,
}
