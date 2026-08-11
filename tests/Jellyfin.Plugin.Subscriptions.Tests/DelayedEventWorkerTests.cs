using Jellyfin.Plugin.Subscriptions.Events;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class DelayedEventWorkerTests
{
    [Theory]
    [InlineData(1, 30)]
    [InlineData(2, 60)]
    [InlineData(3, 120)]
    [InlineData(6, 960)]
    [InlineData(10, 960)]
    public void CalculateRetryDelay_UsesBoundedExponentialBackoff(
        int attemptCount,
        int expectedDelaySeconds)
    {
        var delay = DelayedEventWorker.CalculateRetryDelay(attemptCount);

        Assert.Equal(TimeSpan.FromSeconds(expectedDelaySeconds), delay);
    }
}
