using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.Social.Abstraction;

public interface ISocialRepository
{
    /// <summary>The settings row, or null while nothing was saved yet. Tracked only when it is to be changed.</summary>
    Task<SocialSettings?> GetSettingsAsync(bool forUpdate = false, CancellationToken cancellationToken = default);

    void AddSettings(SocialSettings settings);

    /// <summary>Every platform account ever found, Facebook first. Tracked only when they are to be changed.</summary>
    Task<IReadOnlyList<SocialAccount>> ListAccountsAsync(bool forUpdate = false, CancellationToken cancellationToken = default);

    void AddAccount(SocialAccount account);
}
