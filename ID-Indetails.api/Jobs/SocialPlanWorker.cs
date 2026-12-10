using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Services.Social.Abstraction;
using ID_Indetails.api.Services.Social.Implementation;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Jobs;

/// <summary>
/// Plans the "Plan with Proton" runs, one at a time (docs/social-media.md, "Planning with Proton"). It is woken when a
/// run is started and looks again every minute anyway. At start-up, a run a restart left running ends failed: its
/// conversation with Proton was lost, and starting it again could schedule a campaign's posts twice.
/// </summary>
public sealed class SocialPlanWorker(
    IServiceScopeFactory scopes,
    SocialPlanSignal signal,
    IOptions<ProtonOptions> options,
    ILogger<SocialPlanWorker> logger) : BackgroundService
{
    private static readonly TimeSpan LookEvery = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.SocialPlanning.WorkerEnabled)
        {
            return;
        }

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ISocialPlanRunner>().EndInterruptedAsync(stoppingToken);
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Ending the planning runs a restart interrupted failed.");
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                bool planned;
                do
                {
                    await using var scope = scopes.CreateAsyncScope();
                    planned = await scope.ServiceProvider.GetRequiredService<ISocialPlanRunner>().ProcessNextAsync(stoppingToken);
                }
                while (planned && !stoppingToken.IsCancellationRequested);

                await signal.WaitAsync(LookEvery, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "The social media planning worker failed; it tries again in a minute.");
                await Task.Delay(LookEvery, stoppingToken).ContinueWith(_ => { }, TaskScheduler.Default);
            }
        }
    }
}
