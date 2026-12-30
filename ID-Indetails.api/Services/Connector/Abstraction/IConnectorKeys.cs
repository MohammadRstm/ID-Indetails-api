using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Services.Connector.Abstraction;

/// <summary>What the connector signs: the short-lived access keys the apps call with, and the codes of the Confirm cards.</summary>
public interface IConnectorKeys
{
    /// <summary>An access key for one connection. It opens the connector and nothing else, and says who and which connection, never what they may do.</summary>
    (string Key, DateTime ExpiresAt) NewAccessKey(long userId, Guid connectionId, RefreshTokenClient app);

    /// <summary>
    /// The code that confirms one change, for one person on one connection. Only the card gets it, never the AI, so a yes
    /// can come only from someone pressing Confirm. It is worked out, not stored, and worthless once the change is decided or lapses.
    /// </summary>
    string ConfirmCode(Guid actionId, long userId, Guid connectionId);
}
