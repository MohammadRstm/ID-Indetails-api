using ID_Indetails.api.Services.Talent.Abstraction;

namespace ID_Indetails.api.Jobs;

/// <summary>
/// The Talent area's upkeep, every six hours, the first an hour after start-up: closes jobs past their closing day and
/// deletes applicants past the time they are kept (docs/talent.md).
/// </summary>
public sealed class TalentCleanupJob(IServiceScopeFactory scopes, ILogger<TalentCleanupJob> logger) : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromHours(6);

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
                var handled = await scope.ServiceProvider.GetRequiredService<ITalentMaintenance>().RunAsync(stoppingToken);
                if (handled > 0)
                {
                    logger.LogInformation("The Talent area's clean-up closed or deleted {Count} jobs and applicants.", handled);
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "The Talent area's clean-up failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
