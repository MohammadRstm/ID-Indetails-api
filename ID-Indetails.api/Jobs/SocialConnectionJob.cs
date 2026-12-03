using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Services.Push.Abstraction;
using ID_Indetails.api.Services.Realtime.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Jobs;

/// <summary>
/// Looks at the connection to Meta once a day, so a token that ended or lost a permission is found before a scheduled
/// post fails on it. The first look is ten minutes after start-up.
/// </summary>
public sealed class SocialConnectionJob(
    IServiceScopeFactory scopes,
    IOptions<MetaOptions> meta,
    IOptions<SocialPublishingOptions> options,
    ILogger<SocialConnectionJob> logger) : BackgroundService
{
    private static readonly TimeSpan FirstAfter = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan Every = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!meta.Value.Enabled || !options.Value.ConnectionCheckEnabled)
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
                    await scope.ServiceProvider.GetRequiredService<ISocialConnectionWatch>().CheckAsync(stoppingToken);
                    await scope.ServiceProvider.GetRequiredService<ILiveUpdates>().FlushAsync(stoppingToken);
                    await scope.ServiceProvider.GetRequiredService<IPushQueue>().FlushAsync(stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "The daily look at the connection to Meta failed.");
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
