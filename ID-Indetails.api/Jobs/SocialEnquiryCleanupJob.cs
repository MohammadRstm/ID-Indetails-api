using ID_Indetails.api.Services.Social.Abstraction;

namespace ID_Indetails.api.Jobs;

/// <summary>
/// Once a day, deletes the website enquiries kept for 12 months that no client came of: people's details aren't kept
/// longer than they are of use (docs/social-media.md, "Enquiries").
/// </summary>
public sealed class SocialEnquiryCleanupJob(IServiceScopeFactory scopes, ILogger<SocialEnquiryCleanupJob> logger) : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        using var timer = new PeriodicTimer(Every);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var deleted = await scope.ServiceProvider.GetRequiredService<ISocialEnquiriesService>().DeleteExpiredAsync(stoppingToken);
                if (deleted > 0)
                {
                    logger.LogInformation("Deleted {Count} website enquiries kept past their time.", deleted);
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Deleting old website enquiries failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
