using System.Text.Json;
using Jellyfin.Plugin.Subscriptions.Configuration;
using Jellyfin.Plugin.Subscriptions.Core;
using Jellyfin.Plugin.Subscriptions.Data;
using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Providers;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Subscriptions.Events;

/// <summary>Dispatches durable deliveries with authorization rechecks and bounded retries.</summary>
public sealed class DeliveryDispatcher : IDeliveryDispatcher
{
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(2);
    private readonly IDeliveryRepository _deliveryRepository;
    private readonly INotificationChannelRepository _channelRepository;
    private readonly ISubscriptionRepository _subscriptionRepository;
    private readonly IMetadataResolver _metadataResolver;
    private readonly IUserMediaAccessPolicy _accessPolicy;
    private readonly IRuleMatcher _ruleMatcher;
    private readonly INotificationComposer _composer;
    private readonly INotificationProviderCatalog _providerCatalog;
    private readonly IChannelConfigProtector _configProtector;
    private readonly ISubscriptionConfigurationProvider _configurationProvider;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DeliveryDispatcher> _logger;

    /// <summary>Initializes the dispatcher.</summary>
    public DeliveryDispatcher(
        IDeliveryRepository deliveryRepository,
        INotificationChannelRepository channelRepository,
        ISubscriptionRepository subscriptionRepository,
        IMetadataResolver metadataResolver,
        IUserMediaAccessPolicy accessPolicy,
        IRuleMatcher ruleMatcher,
        INotificationComposer composer,
        INotificationProviderCatalog providerCatalog,
        IChannelConfigProtector configProtector,
        ISubscriptionConfigurationProvider configurationProvider,
        TimeProvider timeProvider,
        ILogger<DeliveryDispatcher> logger)
    {
        _deliveryRepository = deliveryRepository;
        _channelRepository = channelRepository;
        _subscriptionRepository = subscriptionRepository;
        _metadataResolver = metadataResolver;
        _accessPolicy = accessPolicy;
        _ruleMatcher = ruleMatcher;
        _composer = composer;
        _providerCatalog = providerCatalog;
        _configProtector = configProtector;
        _configurationProvider = configurationProvider;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<int> DispatchBatchAsync(CancellationToken cancellationToken)
    {
        var configuration = _configurationProvider.Current;
        if (configuration is null || !configuration.Enabled)
        {
            return 0;
        }

        var maximumAttempts = Math.Clamp(configuration.MaxDeliveryAttempts, 1, 10);
        var now = _timeProvider.GetUtcNow();
        var deliveries = await _deliveryRepository.LeaseDueAsync(
            20,
            now,
            LeaseDuration,
            maximumAttempts,
            cancellationToken).ConfigureAwait(false);
        foreach (var delivery in deliveries)
        {
            await DispatchOneAsync(delivery, configuration, maximumAttempts, cancellationToken).ConfigureAwait(false);
        }

        return deliveries.Count;
    }

    private async Task DispatchOneAsync(
        Delivery delivery,
        SubscriptionRuntimeOptions configuration,
        int maximumAttempts,
        CancellationToken cancellationToken)
    {
        try
        {
            if (!IsUserAllowed(delivery.UserId, configuration))
            {
                await SkipAsync(delivery.Id, "user_not_allowed", cancellationToken).ConfigureAwait(false);
                return;
            }

            if (delivery.ItemId is not { } itemId || !TryInferKind(delivery.AggregateKey, out var mediaKind))
            {
                await SkipAsync(delivery.Id, "invalid_delivery_item", cancellationToken).ConfigureAwait(false);
                return;
            }

            var media = await _metadataResolver.ResolveAsync(itemId, mediaKind, cancellationToken).ConfigureAwait(false);
            if (media is null)
            {
                await SkipAsync(delivery.Id, "media_unavailable", cancellationToken).ConfigureAwait(false);
                return;
            }

            var access = await _accessPolicy.CanDeliverAsync(
                delivery.UserId,
                itemId,
                cancellationToken).ConfigureAwait(false);
            if (!access.Allowed)
            {
                await SkipAsync(delivery.Id, "access_denied", cancellationToken).ConfigureAwait(false);
                return;
            }

            var channel = await _channelRepository.GetAsync(
                delivery.UserId,
                delivery.ChannelId,
                cancellationToken).ConfigureAwait(false);
            if (channel is null || !channel.Enabled
                || !configuration.AllowedProviders.Contains(channel.Provider, StringComparer.OrdinalIgnoreCase))
            {
                await SkipAsync(delivery.Id, "channel_unavailable", cancellationToken).ConfigureAwait(false);
                return;
            }

            if (!_providerCatalog.TryGet(channel.Provider, out var provider) || provider is null)
            {
                await SkipAsync(delivery.Id, "provider_unavailable", cancellationToken).ConfigureAwait(false);
                return;
            }

            var matchedSubscriptions = await ResolveCurrentMatchesAsync(
                delivery,
                media,
                configuration,
                cancellationToken).ConfigureAwait(false);
            if (matchedSubscriptions.Count == 0)
            {
                await SkipAsync(delivery.Id, "subscriptions_no_longer_match", cancellationToken).ConfigureAwait(false);
                return;
            }

            var providerConfiguration = DeserializeProviderConfiguration(
                _configProtector.Unprotect(channel.ProtectedConfig));
            var notification = _composer.Compose(
                new LogicalNotification
                {
                    UserId = delivery.UserId,
                    AggregateKey = delivery.AggregateKey,
                    Media = media,
                    MatchedSubscriptions = matchedSubscriptions
                },
                channel.PrivacyLevel,
                channel.NotificationSourceName);
            await provider.SendAsync(notification, providerConfiguration, cancellationToken).ConfigureAwait(false);
            await _deliveryRepository.MarkSentAsync(
                delivery.Id,
                _timeProvider.GetUtcNow(),
                cancellationToken).ConfigureAwait(false);
            await TryRecordChannelHealthAsync(
                delivery,
                succeeded: true,
                errorCode: null,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (NotificationProviderException exception)
        {
            await TryRecordChannelHealthAsync(
                delivery,
                succeeded: false,
                errorCode: exception.Code,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            await RecordFailureAsync(
                delivery,
                exception.Retryable ? maximumAttempts : delivery.AttemptCount,
                exception.Code,
                cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            await TryRecordChannelHealthAsync(
                delivery,
                succeeded: false,
                errorCode: "invalid_channel_configuration",
                cancellationToken: cancellationToken).ConfigureAwait(false);
            await SkipAsync(delivery.Id, "invalid_channel_configuration", cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                "Delivery dispatch failed with exception type {ExceptionType}; no media metadata or secrets were logged",
                exception.GetType().Name);
            await RecordFailureAsync(
                delivery,
                maximumAttempts,
                "dispatch_unexpected_error",
                cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<IReadOnlyList<Subscription>> ResolveCurrentMatchesAsync(
        Delivery delivery,
        ResolvedMedia media,
        SubscriptionRuntimeOptions configuration,
        CancellationToken cancellationToken)
    {
        var ids = JsonSerializer.Deserialize<string[]>(delivery.MatchedSubscriptionsJson) ?? [];
        var subscriptionIds = ids
            .Select(value => Guid.TryParse(value, out var subscriptionId) ? subscriptionId : (Guid?)null)
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .ToArray();
        var subscriptions = (await _subscriptionRepository.ListByIdsAsync(
                delivery.UserId,
                subscriptionIds,
                cancellationToken).ConfigureAwait(false))
            .Where(subscription => configuration.AllowedTargetTypes.Contains(subscription.TargetType))
            .ToArray();

        return _ruleMatcher.Match(subscriptions, media);
    }

    private async Task RecordFailureAsync(
        Delivery delivery,
        int maximumAttempts,
        string code,
        CancellationToken cancellationToken)
    {
        var exponent = Math.Clamp(delivery.AttemptCount - 1, 0, 5);
        var delay = TimeSpan.FromSeconds(30 * Math.Pow(2, exponent));
        await _deliveryRepository.MarkFailedAttemptAsync(
            delivery.Id,
            maximumAttempts,
            _timeProvider.GetUtcNow() + delay,
            code,
            cancellationToken).ConfigureAwait(false);
    }

    private Task SkipAsync(Guid deliveryId, string reason, CancellationToken cancellationToken) =>
        _deliveryRepository.MarkSkippedAsync(deliveryId, reason, cancellationToken);

    private async Task TryRecordChannelHealthAsync(
        Delivery delivery,
        bool succeeded,
        string? errorCode,
        CancellationToken cancellationToken)
    {
        try
        {
            await _channelRepository.RecordHealthAsync(
                delivery.UserId,
                delivery.ChannelId,
                succeeded,
                isTest: false,
                attemptedAt: _timeProvider.GetUtcNow(),
                errorCode: errorCode,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(
                "Failed to persist nonsecret channel health with exception type {ExceptionType}",
                exception.GetType().Name);
        }
    }

    private static IReadOnlyDictionary<string, string> DeserializeProviderConfiguration(string json) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(json)
        ?? throw new JsonException("Provider configuration must be a JSON object.");

    private static bool TryInferKind(string aggregateKey, out SupportedMediaKind kind)
    {
        if (aggregateKey.StartsWith("item:", StringComparison.Ordinal))
        {
            kind = SupportedMediaKind.Movie;
            return true;
        }

        if (aggregateKey.StartsWith("series:", StringComparison.Ordinal))
        {
            kind = SupportedMediaKind.Episode;
            return true;
        }

        kind = default;
        return false;
    }

    private static bool IsUserAllowed(Guid userId, SubscriptionRuntimeOptions configuration) =>
        configuration.AllowAllAuthorizedUsers
        || configuration.AllowedUserIds.Any(value => Guid.TryParse(value, out var allowed) && allowed == userId);
}
