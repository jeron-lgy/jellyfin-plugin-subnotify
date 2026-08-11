using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Subscriptions.Events;

/// <summary>Continuously drains durable outbound deliveries without blocking Jellyfin event callbacks.</summary>
public sealed class DeliveryDispatchWorker : BackgroundService
{
    private readonly IDeliveryDispatcher _dispatcher;
    private readonly ILogger<DeliveryDispatchWorker> _logger;

    /// <summary>Initializes the delivery worker.</summary>
    public DeliveryDispatchWorker(
        IDeliveryDispatcher dispatcher,
        ILogger<DeliveryDispatchWorker> logger)
    {
        _dispatcher = dispatcher;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var leased = await _dispatcher.DispatchBatchAsync(stoppingToken).ConfigureAwait(false);
                if (leased > 0)
                {
                    continue;
                }

                await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    "Delivery worker recovered from exception type {ExceptionType}; no media metadata or secrets were logged",
                    exception.GetType().Name);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken).ConfigureAwait(false);
            }
        }
    }
}
