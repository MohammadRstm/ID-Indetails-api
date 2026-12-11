using ID_Indetails.api.Business.Website;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Services.GoogleAnalytics.Abstraction;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>Google Analytics for the tests: answers set by the test, calls counted, and a switch to fail. Never the internet.</summary>
public sealed class FakeGoogleAnalytics : IGoogleAnalyticsClient
{
    public static readonly AnalyticsCounts NoCounts = new(0, 0, 0, 0, 0, 0, 0, 0);

    public static readonly GoogleAnalyticsReport NothingRecorded = new(NoCounts, NoCounts, [], [], [], [], [], [], [], [], [], false, "Asia/Beirut");

    public GoogleAnalyticsReport Report { get; set; } = NothingRecorded;

    public GoogleAnalyticsRealtime Realtime { get; set; } = new(0, new long[30], [], []);

    /// <summary>Answers as Google does when it fails.</summary>
    public bool Down { get; set; }

    /// <summary>The periods asked for, in order.</summary>
    public List<AnalyticsPeriod> Periods { get; } = [];

    public int RealtimeCalls { get; private set; }

    /// <summary>What Google holds under the tagged links, whatever days are asked for.</summary>
    public List<AnalyticsTaggedVisits> Tagged { get; } = [];

    public void Reset()
    {
        Report = NothingRecorded;
        Realtime = new(0, new long[30], [], []);
        Down = false;
        Periods.Clear();
        RealtimeCalls = 0;
        Tagged.Clear();
    }

    public Task<GoogleAnalyticsReport> ReportAsync(AnalyticsPeriod period, CancellationToken cancellationToken = default)
    {
        Periods.Add(period);
        return Down ? throw Unavailable() : Task.FromResult(Report);
    }

    public Task<GoogleAnalyticsRealtime> RealtimeAsync(CancellationToken cancellationToken = default)
    {
        RealtimeCalls++;
        return Down ? throw Unavailable() : Task.FromResult(Realtime);
    }

    public Task<IReadOnlyList<AnalyticsTaggedVisits>> TaggedVisitsAsync(
        DateOnly from, DateOnly to, string campaignPrefix, CancellationToken cancellationToken = default)
        => Down
            ? throw Unavailable()
            : Task.FromResult<IReadOnlyList<AnalyticsTaggedVisits>>(
                Tagged.Where(v => v.Campaign.StartsWith(campaignPrefix, StringComparison.OrdinalIgnoreCase)).ToList());

    private static ServiceUnavailableException Unavailable()
        => new(ErrorCodes.WebsiteAnalyticsUnavailable, WebsiteAnalyticsRules.UnavailableMessage);
}
