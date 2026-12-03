using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Services.Push.Abstraction;
using ID_Indetails.api.Services.Realtime.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;
using ID_Indetails.api.Services.Social.Implementation;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Jobs;

/// <summary>
/// Sends social media posts whose time has come. It is woken when someone sends a post now, and looks again every
/// half minute, which is what makes a scheduled post go out on time and picks up what a restart cut off.
/// </summary>
public sealed class SocialPublishJob(
    IServiceScopeFactory scopes,
    SocialPublishSignal signal,
    IOptions<SocialPublishingOptions> options,
    ILogger<SocialPublishJob> logger) : BackgroundService
{
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using (var scope = scopes.CreateAsyncScope())
                {
                    await scope.ServiceProvider.GetRequiredService<ISocialPublisher>().RunAsync(stoppingToken);
                    // what the run staged for people: the live signal and the pushes of its notifications
                    await scope.ServiceProvider.GetRequiredService<ILiveUpdates>().FlushAsync(stoppingToken);
                    await scope.ServiceProvider.GetRequiredService<IPushQueue>().FlushAsync(stoppingToken);
                }

                await signal.WaitAsync(LookEvery, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Publishing social media posts failed; it tries again in half a minute.");
                await Task.Delay(LookEvery, stoppingToken).ContinueWith(_ => { }, TaskScheduler.Default);
            }
        }
    }
}
