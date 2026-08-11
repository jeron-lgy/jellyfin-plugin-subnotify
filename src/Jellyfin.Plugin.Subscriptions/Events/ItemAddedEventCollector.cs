using Jellyfin.Plugin.Subscriptions.Configuration;
using Jellyfin.Plugin.Subscriptions.Domain;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Subscriptions.Events;

/// <summary>Collects nonvirtual Movie and Episode ItemAdded events.</summary>
public sealed class ItemAddedEventCollector : IHostedService
{
    private readonly ILibraryManager _libraryManager;
    private readonly IEventQueue _eventQueue;
    private readonly ISubscriptionConfigurationProvider _configurationProvider;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ItemAddedEventCollector> _logger;

    /// <summary>Initializes the collector.</summary>
    public ItemAddedEventCollector(
        ILibraryManager libraryManager,
        IEventQueue eventQueue,
        ISubscriptionConfigurationProvider configurationProvider,
        TimeProvider timeProvider,
        ILogger<ItemAddedEventCollector> logger)
    {
        _libraryManager = libraryManager;
        _eventQueue = eventQueue;
        _configurationProvider = configurationProvider;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _libraryManager.ItemAdded += OnItemAdded;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        _libraryManager.ItemAdded -= OnItemAdded;
        return Task.CompletedTask;
    }

    private void OnItemAdded(object? sender, ItemChangeEventArgs eventArgs)
    {
        if (eventArgs.Item.IsVirtualItem)
        {
            return;
        }

        var kind = eventArgs.Item switch
        {
            Movie => (SupportedMediaKind?)SupportedMediaKind.Movie,
            Episode => SupportedMediaKind.Episode,
            _ => null
        };

        if (kind is null)
        {
            return;
        }

        var collectedAt = _timeProvider.GetUtcNow();
        var configuredDelay = _configurationProvider.Current?.MetadataDelaySeconds ?? 45;
        var processAfter = collectedAt + TimeSpan.FromSeconds(Math.Clamp(configuredDelay, 5, 600));
        if (!_eventQueue.TryEnqueue(
                new QueuedMediaEvent(eventArgs.Item.Id, kind.Value, collectedAt),
                processAfter))
        {
            _logger.LogWarning("Jellyfin SubNotify could not persist an ItemAdded event; catch-up processing is required");
        }
    }
}
