using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Jobs;

/// <summary>
/// Once a day, reads the website visits Hourline's tagged links brought and keeps them by day. It does nothing while
/// Google Analytics isn't switched on, and a failed reading is tried again the next day, never sooner: Google counts
/// errors against a small quota.
/// </summary>
public sealed class SocialLinkVisitsJob(
    IServiceScopeFactory scopes, IOptions<GoogleAnalyticsOptions> analytics, ILogger<SocialLinkVisitsJob> logger) : BackgroundService
{
    private static readonly TimeSpan FirstAfter = TimeSpan.FromMinutes(25);
    private static readonly TimeSpan Every = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!analytics.Value.Enabled)
        {
            return;
        }

        try
        {
            await Task.Delay(FirstAfter, stoppingToken);
            using var timer = new PeriodicTimer(Every);
            do
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var kept = await scope.ServiceProvider.GetRequiredService<ISocialLinkVisitsReader>().ReadAsync(stoppingToken);
                    logger.LogInformation("Read the visits of the tagged links: {Count} rows kept.", kept);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "Reading the visits of the tagged links failed.");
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
