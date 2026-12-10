using System.Collections.Concurrent;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>Wakes the planning worker when a run is started.</summary>
public sealed class SocialPlanSignal : WakeSignal;

/// <summary>
/// What this process holds of "Plan with Proton" runs: the one being planned, so stopping it cancels the campaign
/// Proton is working on at once, and a gate so two runs can't be started at the same moment. The API runs as one
/// process; the database's conditional updates keep the run's state right either way.
/// </summary>
public sealed class SocialPlanRunControl
{
    private readonly ConcurrentDictionary<long, CancellationTokenSource> _running = new();

    /// <summary>Held while a run is checked and started.</summary>
    public SemaphoreSlim Starting { get; } = new(1, 1);

    /// <summary>The token a run is planned under: cancelled when it is stopped or the API stops.</summary>
    public CancellationToken Track(long runId, CancellationToken stopping)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        _running[runId] = source;
        return source.Token;
    }

    public void Untrack(long runId)
    {
        if (_running.TryRemove(runId, out var source))
        {
            source.Dispose();
        }
    }

    public void Cancel(long runId)
    {
        if (_running.TryGetValue(runId, out var source))
        {
            try
            {
                source.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // it finished meanwhile
            }
        }
    }
}
