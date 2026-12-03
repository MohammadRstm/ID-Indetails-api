namespace ID_Indetails.api.Enums;

/// <summary>How a platform account stood at the last connection check. Stored as snake_case.</summary>
public enum SocialAccountStatus
{
    /// <summary>Hourline can publish to it.</summary>
    Ok,

    /// <summary>Something has to be fixed first; the account's note says what.</summary>
    NeedsAttention,

    /// <summary>The server's settings no longer name it. It stays, because its posts point to it.</summary>
    Disconnected,
}
