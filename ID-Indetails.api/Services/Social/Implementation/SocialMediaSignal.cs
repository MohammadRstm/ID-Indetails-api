namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>Wakes a background job as soon as there is work, so it doesn't wait for its next look.</summary>
public abstract class WakeSignal
{
    private readonly SemaphoreSlim _arrived = new(0, 1);

    public void Wake()
    {
        lock (_arrived)
        {
            if (_arrived.CurrentCount == 0)
            {
                _arrived.Release();
            }
        }
    }

    /// <summary>Returns when woken, or after <paramref name="atMost"/>.</summary>
    public Task WaitAsync(TimeSpan atMost, CancellationToken cancellationToken) => _arrived.WaitAsync(atMost, cancellationToken);
}

/// <summary>Wakes the library's worker when an item arrives.</summary>
public sealed class SocialMediaSignal : WakeSignal;

/// <summary>Wakes the publishing job when a post is to go out now.</summary>
public sealed class SocialPublishSignal : WakeSignal;
