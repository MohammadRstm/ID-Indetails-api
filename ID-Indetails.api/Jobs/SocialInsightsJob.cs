using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Jobs;

/// <summary>
/// Reads the platforms' figures for the company's accounts and recent posts once a day, so the Analytics page and
/// Proton answer from Hourline's own tables and never wait on a platform. The first reading is twenty minutes after
/// start-up.
/// </summary>
public sealed class SocialInsightsJob(
    IServiceScopeFactory scopes,
    IOptions<MetaOptions> meta,
    IOptions<SocialAnalyticsOptions> options,
    ILogger<SocialInsightsJob> logger) : BackgroundService
{
    private static readonly TimeSpan FirstAfter = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan Every = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!meta.Value.Enabled || !options.Value.Enabled)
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
                    var read = await scope.ServiceProvider.GetRequiredService<ISocialInsightsReader>().ReadAsync(stoppingToken);
                    logger.LogInformation("Read the social media figures of {Count} accounts and posts.", read);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "Reading the social media figures failed.");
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
