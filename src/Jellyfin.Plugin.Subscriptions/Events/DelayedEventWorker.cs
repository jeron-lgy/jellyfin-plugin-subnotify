using Jellyfin.Plugin.Subscriptions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Subscriptions.Events;

/// <summary>Leases durable ItemAdded events and applies bounded metadata compensation retries.</summary>
public sealed class DelayedEventWorker : BackgroundService
{
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(1);
    private readonly IEventQueue _eventQueue;
    private readonly IQueuedMediaHandler _handler;
    private readonly ISubscriptionConfigurationProvider _configurationProvider;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DelayedEventWorker> _logger;
    private DateTimeOffset _nextPruneAt = DateTimeOffset.MinValue;

    /// <summary>Initializes the worker.</summary>
    public DelayedEventWorker(
        IEventQueue eventQueue,
        IQueuedMediaHandler handler,
        ISubscriptionConfigurationProvider configurationProvider,
        TimeProvider timeProvider,
        ILogger<DelayedEventWorker> logger)
    {
        _eventQueue = eventQueue;
        _handler = handler;
        _configurationProvider = configurationProvider;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var configuration = _configurationProvider.Current;
            var maximumAttempts = Math.Clamp(configuration?.MaxMetadataAttempts ?? 6, 1, 12);
            var now = _timeProvider.GetUtcNow();
            if (now >= _nextPruneAt)
            {
                try
                {
                    await _eventQueue.PruneTerminalBeforeAsync(
                        now.AddDays(-30),
                        stoppingToken).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    _logger.LogWarning(
                        "Could not prune old terminal ItemAdded diagnostics; exception type {ExceptionType} was redacted",
                        exception.GetType().Name);
                }

                _nextPruneAt = now.AddDays(1);
            }

            IReadOnlyList<DurableMediaEvent> events;
            try
            {
                events = await _eventQueue.LeaseDueAsync(
                    20,
                    now,
                    LeaseDuration,
                    maximumAttempts,
                    stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    "Durable ItemAdded inbox polling failed with exception type {ExceptionType}; no exception message or media metadata was logged",
                    exception.GetType().Name);
                await Task.Delay(IdleDelay, _timeProvider, stoppingToken).ConfigureAwait(false);
                continue;
            }

            if (events.Count == 0)
            {
                await Task.Delay(IdleDelay, _timeProvider, stoppingToken).ConfigureAwait(false);
                continue;
            }

            foreach (var durableEvent in events)
            {
                await ProcessOneAsync(durableEvent, maximumAttempts, stoppingToken).ConfigureAwait(false);
            }
        }
    }

    private async Task ProcessOneAsync(
        DurableMediaEvent durableEvent,
        int maximumAttempts,
        CancellationToken cancellationToken)
    {
        var mediaEvent = new QueuedMediaEvent(
            durableEvent.ItemId,
            durableEvent.Kind,
            durableEvent.CollectedAt);
        try
        {
            var result = await _handler.HandleAsync(mediaEvent, cancellationToken).ConfigureAwait(false);
            var now = _timeProvider.GetUtcNow();
            if (result.Retryable)
            {
                await _eventQueue.MarkFailedAttemptAsync(
                    durableEvent.EventId,
                    maximumAttempts,
                    now + CalculateRetryDelay(durableEvent.AttemptCount),
                    now,
                    result.OutcomeCode,
                    cancellationToken).ConfigureAwait(false);
                return;
            }

            await _eventQueue.MarkCompletedAsync(
                durableEvent.EventId,
                now,
                result.OutcomeCode,
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(
                "Deferred ItemAdded processing failed with exception type {ExceptionType}; no exception message or media metadata was logged",
                exception.GetType().Name);
            var now = _timeProvider.GetUtcNow();
            await _eventQueue.MarkFailedAttemptAsync(
                durableEvent.EventId,
                maximumAttempts,
                now + CalculateRetryDelay(durableEvent.AttemptCount),
                now,
                "pipeline_unexpected_error",
                cancellationToken).ConfigureAwait(false);
        }
    }

    internal static TimeSpan CalculateRetryDelay(int attemptCount)
    {
        var exponent = Math.Clamp(attemptCount - 1, 0, 5);
        return TimeSpan.FromSeconds(30 * Math.Pow(2, exponent));
    }
}
