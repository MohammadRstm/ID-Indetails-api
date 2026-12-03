using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Services.Social.Abstraction;
using ID_Indetails.api.Services.Social.Implementation;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Jobs;

/// <summary>
/// Prepares the social media library's new items one at a time, so reading a large picture never happens twice at
/// once (the API has 2 GB of memory). It is woken when an item arrives and looks again every minute anyway, which
/// picks up what a restart or an unreachable content store left waiting.
/// </summary>
public sealed class SocialMediaWorker(
    IServiceScopeFactory scopes,
    SocialMediaSignal signal,
    IOptions<SocialMediaOptions> options,
    ILogger<SocialMediaWorker> logger) : BackgroundService
{
    private static readonly TimeSpan LookEvery = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.WorkerEnabled)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                bool prepared;
                do
                {
                    await using var scope = scopes.CreateAsyncScope();
                    prepared = await scope.ServiceProvider.GetRequiredService<ISocialMediaProcessor>().ProcessNextAsync(stoppingToken);
                }
                while (prepared && !stoppingToken.IsCancellationRequested);

                await signal.WaitAsync(LookEvery, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "The social media library's worker failed; it tries again in a minute.");
                await Task.Delay(LookEvery, stoppingToken).ContinueWith(_ => { }, TaskScheduler.Default);
            }
        }
    }
}
