namespace ID_Indetails.api.Enums;

/// <summary>Where a social media post stands. Stored as snake_case.</summary>
public enum SocialPostStatus
{
    /// <summary>Being written. Nothing leaves Hourline.</summary>
    Draft,

    /// <summary>Sent by its author for someone who publishes to approve.</summary>
    AwaitingApproval,

    /// <summary>Approved, with a time: the publishing job sends it out then.</summary>
    Scheduled,

    /// <summary>Going out now.</summary>
    Publishing,

    /// <summary>Out on every platform it was meant for.</summary>
    Published,

    /// <summary>Out on some platforms; the others failed or need a look.</summary>
    PartlyPublished,

    /// <summary>It reached no platform.</summary>
    Failed,
}
