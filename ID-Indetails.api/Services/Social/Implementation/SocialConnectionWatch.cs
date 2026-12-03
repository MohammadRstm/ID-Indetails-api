using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// The daily look at the connection to Meta (docs/social-media.md, "The connection"): the same check a person runs
/// from Accounts, so a token that ended or lost a permission is found before a scheduled post fails on it. Whoever
/// publishes is told once a day while something needs attention.
/// </summary>
public sealed class SocialConnectionWatch(
    ISocialConnectionService connection,
    SocialNotifier notifier,
    IUnitOfWork unitOfWork,
    IClock clock,
    ILogger<SocialConnectionWatch> logger) : ISocialConnectionWatch
{
    public async Task<int> CheckAsync(CancellationToken cancellationToken = default)
    {
        int findings;
        try
        {
            var checkedNow = await connection.CheckAsync(cancellationToken);
            findings = checkedNow.Problems.Count + checkedNow.Accounts.Count(a => a.Status == SocialAccountStatus.NeedsAttention);
        }
        catch (ServiceUnavailableException exception)
        {
            // not set up, or Meta can't be reached: nothing was learnt, and tomorrow's look tries again
            logger.LogInformation("The daily look at the connection to Meta learnt nothing: {Code}.", exception.Code);
            return 0;
        }

        if (findings > 0)
        {
            await notifier.ConnectionAsync(findings, $"social-connection-{clock.CompanyToday:yyyy-MM-dd}", cancellationToken);
            await notifier.ChangedAsync(cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return findings;
    }
}
