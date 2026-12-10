using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Jobs;

/// <summary>
/// Reads the company's ad account once a day and the Page's new leads every <c>Social:Ads:LeadsEveryMinutes</c>, so the
/// Ads and Leads pages, the company overview and Proton answer from Hourline's own tables. The first run is twenty
/// minutes after start-up.
/// </summary>
public sealed class SocialAdsJob(
    IServiceScopeFactory scopes,
    IOptions<MetaOptions> meta,
    IOptions<SocialAdsOptions> options,
    ILogger<SocialAdsJob> logger) : BackgroundService
{
    private static readonly TimeSpan FirstAfter = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan AdsEvery = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!meta.Value.Enabled || !options.Value.Enabled || !options.Value.ReadingEnabled)
        {
            return;
        }

        DateTime? adsReadAt = null;
        try
        {
            await Task.Delay(FirstAfter, stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(options.Value.LeadsEveryMinutes));
            do
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var reader = scope.ServiceProvider.GetRequiredService<ISocialAdsReader>();
                    var leads = await reader.ReadLeadsAsync(stoppingToken);
                    if (leads > 0)
                    {
                        logger.LogInformation("{Count} new leads arrived.", leads);
                    }

                    if (adsReadAt is null || DateTime.UtcNow - adsReadAt >= AdsEvery)
                    {
                        var read = await reader.ReadAdsAsync(stoppingToken);
                        adsReadAt = DateTime.UtcNow;
                        logger.LogInformation("Read {Count} ad campaigns.", read);
                    }
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "Reading the ads or leads failed.");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // the API is stopping
        }
    }
}
