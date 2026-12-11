using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// The connection to Meta (docs/social-media.md, "The connection"). A check asks Meta three things and keeps the
/// accounts it finds in <c>social_accounts</c>. What isn't about one account (the problems, the token's end, Instagram's
/// allowance) is the same for everyone who may see it, so the last check's is kept in memory until the next one.
/// </summary>
public sealed class SocialConnectionService(
    IMetaClient meta,
    ISocialRepository social,
    IUnitOfWork unitOfWork,
    IMemoryCache cache,
    IClock clock,
    IOptions<MetaOptions> options) : ISocialConnectionService
{
    private const string LastCheckKey = "social:connection:last-check";

    private const string UnlinkedNote = "This Instagram account is no longer linked to the Facebook Page.";

    private sealed record LastCheck(IReadOnlyList<string> Problems, DateTime? TokenExpiresAt, MetaQuota? Quota, DateTime At);

    public async Task<SocialConnectionResponse> GetAsync(CancellationToken cancellationToken = default)
    {
        if (!options.Value.Enabled)
        {
            return new SocialConnectionResponse(false, [], [], null, null, null);
        }

        var accounts = await social.ListAccountsAsync(cancellationToken: cancellationToken);
        var last = cache.Get<LastCheck>(LastCheckKey)
            ?? new LastCheck([], null, null, accounts.Count == 0 ? default : accounts.Max(a => a.LastCheckedAt));
        return ToResponse(accounts, last);
    }

    public async Task<SocialConnectionResponse> CheckAsync(CancellationToken cancellationToken = default)
    {
        if (!options.Value.Enabled)
        {
            throw new ServiceUnavailableException(ErrorCodes.SocialNotConfigured, SocialRules.NotConfiguredMessage);
        }

        var now = clock.UtcNow;
        var (findings, token) = await AskAsync(now, cancellationToken);
        var instagram = findings.Accounts.FirstOrDefault(a => a is { Platform: SocialPlatform.Instagram, Status: SocialAccountStatus.Ok });
        var quota = instagram is null ? null : await QuotaAsync(instagram.ExternalId, cancellationToken);

        var accounts = await social.ListAccountsAsync(forUpdate: true, cancellationToken);
        var kept = Keep(accounts, findings, now);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var check = new LastCheck(findings.Problems, token?.ExpiresAt, quota, now);
        cache.Set(LastCheckKey, check);
        return ToResponse(kept, check);
    }

    /// <summary>The token, then the Page. A refusal from Meta is a finding to show, not a failure of the check.</summary>
    private async Task<(ConnectionFindings Findings, MetaToken? Token)> AskAsync(DateTime now, CancellationToken cancellationToken)
    {
        MetaToken token;
        try
        {
            token = await meta.InspectTokenAsync(cancellationToken);
        }
        catch (MetaRefusedException refused)
        {
            return (new ConnectionFindings([SocialRules.AppRefused(refused.Code)], []), null);
        }

        MetaPage? page = null;
        if (token.IsValid)
        {
            try
            {
                page = await meta.GetPageAsync(cancellationToken);
            }
            catch (MetaRefusedException)
            {
                // SocialRules.Check says the Page couldn't be opened
            }
        }

        return (SocialRules.Check(token, page, now), token);
    }

    private async Task<MetaQuota?> QuotaAsync(string instagramAccountId, CancellationToken cancellationToken)
    {
        try
        {
            return await meta.GetInstagramQuotaAsync(instagramAccountId, cancellationToken);
        }
        catch (MetaRefusedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Writes the findings into the stored accounts and returns them all. An account Meta no longer returns stays,
    /// marked: needing attention when nothing could be read, disconnected when another account took its place.
    /// </summary>
    private List<SocialAccount> Keep(IReadOnlyList<SocialAccount> stored, ConnectionFindings findings, DateTime now)
    {
        var all = stored.ToList();
        foreach (var finding in findings.Accounts)
        {
            var account = all.FirstOrDefault(a => a.Platform == finding.Platform && a.ExternalId == finding.ExternalId);
            if (account is null)
            {
                account = new SocialAccount { Platform = finding.Platform, ExternalId = finding.ExternalId, CreatedAt = now };
                social.AddAccount(account);
                all.Add(account);
            }

            account.Name = finding.Name;
            account.Username = finding.Username;
            account.Status = finding.Status;
            account.StatusNote = finding.Note;
            account.LastCheckedAt = now;
        }

        var found = findings.Accounts.Select(f => (f.Platform, f.ExternalId)).ToHashSet();
        foreach (var account in all.Where(a => !found.Contains((a.Platform, a.ExternalId)) && a.Status != SocialAccountStatus.Disconnected))
        {
            if (findings.Accounts.Count == 0)
            {
                account.Status = SocialAccountStatus.NeedsAttention;
                account.StatusNote = findings.Problems.FirstOrDefault();
            }
            else
            {
                account.Status = SocialAccountStatus.Disconnected;
                account.StatusNote = account.Platform == SocialPlatform.Instagram ? UnlinkedNote : SocialRules.DisconnectedNote;
            }

            account.LastCheckedAt = now;
        }

        return all;
    }

    private static SocialConnectionResponse ToResponse(IReadOnlyList<SocialAccount> accounts, LastCheck last)
        => new(
            true,
            accounts.OrderBy(a => a.Platform).ThenBy(a => a.Id)
                .Select(a => new SocialAccountResponse(a.Id, a.Platform, a.ExternalId, a.Name, a.Username, a.Status, a.StatusNote, a.LastCheckedAt))
                .ToList(),
            last.Problems,
            last.TokenExpiresAt,
            last.Quota is { } quota ? new SocialQuotaResponse(quota.Used, quota.Total) : null,
            last.At == default ? null : last.At);
}
