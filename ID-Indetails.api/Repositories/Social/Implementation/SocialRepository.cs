using ID_Indetails.api.Data;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Social.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.Social.Implementation;

public sealed class SocialRepository(IdIndetailsDbContext db) : ISocialRepository
{
    public Task<SocialSettings?> GetSettingsAsync(bool forUpdate = false, CancellationToken cancellationToken = default)
        => (forUpdate ? db.SocialSettings : db.SocialSettings.AsNoTracking()).SingleOrDefaultAsync(cancellationToken);

    public void AddSettings(SocialSettings settings) => db.SocialSettings.Add(settings);

    public async Task<IReadOnlyList<SocialAccount>> ListAccountsAsync(bool forUpdate = false, CancellationToken cancellationToken = default)
        => await (forUpdate ? db.SocialAccounts : db.SocialAccounts.AsNoTracking())
            .OrderBy(a => a.Platform).ThenBy(a => a.Id)
            .ToListAsync(cancellationToken);

    public void AddAccount(SocialAccount account) => db.SocialAccounts.Add(account);
}
