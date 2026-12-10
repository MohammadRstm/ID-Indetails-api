using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Services.LeadSearch.Abstraction;
using ID_Indetails.api.Services.LeadSearch.Implementation;
using ID_Indetails.api.Services.Push.Abstraction;
using ID_Indetails.api.Services.Realtime.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Jobs;

/// <summary>
/// Runs Lead Search's searches and deeper looks, one at a time (docs/lead-search.md, "How a search runs"). It is woken
/// when someone starts one and looks again every half minute. On start it ends the runs a stopped server left running
/// as interrupted, and never runs them again, so nothing is paid twice.
/// </summary>
public sealed class LeadSearchJob(
    IServiceScopeFactory scopes,
    LeadSearchSignal signal,
    IOptions<LeadSearchOptions> options,
    ILogger<LeadSearchJob> logger) : BackgroundService
{
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        var leftoversEnded = false;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using (var scope = scopes.CreateAsyncScope())
                {
                    var runner = scope.ServiceProvider.GetRequiredService<ILeadSearchRunner>();
                    if (!leftoversEnded)
                    {
                        await runner.InterruptLeftoversAsync(stoppingToken);
                        leftoversEnded = true;
                    }

                    var ran = await runner.RunNextAsync(stoppingToken);
                    await scope.ServiceProvider.GetRequiredService<ILiveUpdates>().FlushAsync(stoppingToken);
                    await scope.ServiceProvider.GetRequiredService<IPushQueue>().FlushAsync(stoppingToken);
                    if (ran) continue;
                }

                await signal.WaitAsync(LookEvery, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Running Lead Search failed; it tries again in half a minute.");
                await Task.Delay(LookEvery, stoppingToken).ContinueWith(_ => { }, TaskScheduler.Default);
            }
        }
    }
}
