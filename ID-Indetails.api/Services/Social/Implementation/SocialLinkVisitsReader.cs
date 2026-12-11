using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.GoogleAnalytics.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;

namespace ID_Indetails.api.Services.Social.Implementation;

public sealed class SocialLinkVisitsReader(
    IGoogleAnalyticsClient analytics, ISocialOutcomesRepository outcomes, IUnitOfWork unitOfWork, IClock clock) : ISocialLinkVisitsReader
{
    public async Task<int> ReadAsync(CancellationToken cancellationToken = default)
    {
        var to = clock.CompanyToday;
        var from = to.AddDays(-(SocialLinkRules.ReadDays - 1));
        var read = await analytics.TaggedVisitsAsync(from, to, SocialLinkRules.Prefix, cancellationToken);
        var now = clock.UtcNow;
        // only tags Hourline wrote, on the platforms it writes them for; anything else isn't its to keep
        var rows = read
            .Where(v => v.Day >= from && v.Day <= to && SocialLinkRules.IsOurs(v.Campaign) && SocialLinkRules.PlatformOf(v.Source) is not null)
            .GroupBy(v => (v.Day, Source: v.Source.Trim().ToLowerInvariant(), Medium: Medium(v.Medium), Campaign: v.Campaign.Trim().ToLowerInvariant()))
            .Select(g => new SocialLinkVisit
            {
                Day = g.Key.Day,
                Source = g.Key.Source,
                Medium = g.Key.Medium,
                Campaign = g.Key.Campaign,
                Sessions = Count(g.Sum(v => v.Sessions)),
                Visitors = Count(g.Sum(v => v.Visitors)),
                ContactSends = Count(g.Sum(v => v.ContactSends)),
                ReadAt = now,
            })
            .ToList();
        await outcomes.ReplaceVisitsAsync(from, to, rows, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return rows.Count;
    }

    /// <summary>Paid when the link said so; every other spelling of the medium is an organic visit.</summary>
    private static string Medium(string medium)
        => medium.Trim().ToLowerInvariant() == SocialLinkRules.Paid ? SocialLinkRules.Paid : SocialLinkRules.Organic;

    private static int Count(long value) => (int)Math.Clamp(value, 0, int.MaxValue);
}
