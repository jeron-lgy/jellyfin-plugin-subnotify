namespace Jellyfin.Plugin.Subscriptions.Providers;

/// <summary>Spaces requests sharing one WxPusher application below the documented global limit.</summary>
public interface IWxPusherRateGate
{
    /// <summary>Waits until one request may start.</summary>
    Task WaitAsync(CancellationToken cancellationToken);
}

/// <summary>A process-local, cancellation-aware WxPusher request gate.</summary>
public sealed class WxPusherRateGate : IWxPusherRateGate
{
    private static readonly TimeSpan MinimumInterval = TimeSpan.FromMilliseconds(550);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly TimeProvider _timeProvider;
    private DateTimeOffset _nextRequestAt;

    /// <summary>Initializes the gate.</summary>
    public WxPusherRateGate(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public async Task WaitAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var now = _timeProvider.GetUtcNow();
            var delay = _nextRequestAt - now;
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, _timeProvider, cancellationToken).ConfigureAwait(false);
            }

            _nextRequestAt = _timeProvider.GetUtcNow() + MinimumInterval;
        }
        finally
        {
            _gate.Release();
        }
    }
}
