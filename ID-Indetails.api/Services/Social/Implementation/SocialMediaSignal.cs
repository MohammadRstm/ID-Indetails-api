namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>Wakes the library's worker as soon as something arrives, so it doesn't wait for its next look.</summary>
public sealed class SocialMediaSignal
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
