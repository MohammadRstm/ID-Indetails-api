using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Jobs;

/// <summary>
/// The social media library's upkeep, every hour: clears abandoned uploads, and removes media that has gone unused
/// for the days it is kept. The first run is an hour after start-up.
/// </summary>
public sealed class SocialMediaCleanupJob(
    IServiceScopeFactory scopes,
    IOptions<SocialMediaOptions> options,
    ILogger<SocialMediaCleanupJob> logger) : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.CleanupEnabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(Every);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var handled = await scope.ServiceProvider.GetRequiredService<ISocialMediaMaintenance>().CleanUpAsync(stoppingToken);
                if (handled > 0)
                {
                    logger.LogInformation("The social media library's clean-up handled {Count} uploads and items.", handled);
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "The social media library's clean-up failed.");
            }
        }
    }
}
