namespace Jellyfin.Plugin.Subscriptions.Events;

/// <summary>Leases and processes due outbound deliveries.</summary>
public interface IDeliveryDispatcher
{
    /// <summary>Processes one bounded batch and returns the number of leased deliveries.</summary>
    Task<int> DispatchBatchAsync(CancellationToken cancellationToken);
}
