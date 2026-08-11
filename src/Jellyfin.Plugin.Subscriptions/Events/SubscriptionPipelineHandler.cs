using System.Text.Json;
using Jellyfin.Plugin.Subscriptions.Configuration;
using Jellyfin.Plugin.Subscriptions.Core;
using Jellyfin.Plugin.Subscriptions.Data;
using Jellyfin.Plugin.Subscriptions.Domain;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Subscriptions.Events;

/// <summary>Resolves delayed ItemAdded events and persists channel-specific, idempotent deliveries.</summary>
public sealed class SubscriptionPipelineHandler : IQueuedMediaHandler
{
    private readonly IMetadataResolver _metadataResolver;
    private readonly ISubscriptionRepository _subscriptionRepository;
    private readonly INotificationChannelRepository _channelRepository;
    private readonly IDeliveryRepository _deliveryRepository;
    private readonly IRuleMatcher _ruleMatcher;
    private readonly IAggregationKeyFactory _aggregationKeyFactory;
    private readonly IUserMediaAccessPolicy _accessPolicy;
    private readonly ISubscriptionConfigurationProvider _configurationProvider;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<SubscriptionPipelineHandler> _logger;

    /// <summary>Initializes the pipeline.</summary>
    public SubscriptionPipelineHandler(
        IMetadataResolver metadataResolver,
        ISubscriptionRepository subscriptionRepository,
        INotificationChannelRepository channelRepository,
        IDeliveryRepository deliveryRepository,
        IRuleMatcher ruleMatcher,
        IAggregationKeyFactory aggregationKeyFactory,
        IUserMediaAccessPolicy accessPolicy,
        ISubscriptionConfigurationProvider configurationProvider,
        TimeProvider timeProvider,
        ILogger<SubscriptionPipelineHandler> logger)
    {
        _metadataResolver = metadataResolver;
        _subscriptionRepository = subscriptionRepository;
        _channelRepository = channelRepository;
        _deliveryRepository = deliveryRepository;
        _ruleMatcher = ruleMatcher;
        _aggregationKeyFactory = aggregationKeyFactory;
        _accessPolicy = accessPolicy;
        _configurationProvider = configurationProvider;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<MediaEventHandlingResult> HandleAsync(
        QueuedMediaEvent mediaEvent,
        CancellationToken cancellationToken)
    {
        var configuration = _configurationProvider.Current;
        if (configuration is null || !configuration.Enabled)
        {
            return MediaEventHandlingResult.Completed("subscriptions_disabled");
        }

        var media = await _metadataResolver.ResolveAsync(
            mediaEvent.ItemId,
            mediaEvent.Kind,
            cancellationToken).ConfigureAwait(false);
        if (media is null)
        {
            _logger.LogDebug("Skipped unresolved delayed {MediaKind} event", mediaEvent.Kind);
            return MediaEventHandlingResult.Retry("metadata_unavailable");
        }

        var allowedTargetTypes = new HashSet<SubscriptionTargetType>(configuration.AllowedTargetTypes);
        var subscriptions = await _subscriptionRepository.ListCandidatesAsync(media, cancellationToken).ConfigureAwait(false);
        var candidateSubscriptions = subscriptions
            .Where(subscription => allowedTargetTypes.Contains(subscription.TargetType))
            .ToArray();
        if (candidateSubscriptions.Length == 0)
        {
            return MediaEventHandlingResult.Completed("no_candidate_subscriptions");
        }

        var allowedUsers = ParseAllowedUsers(configuration.AllowedUserIds);
        var allowedProviders = new HashSet<string>(configuration.AllowedProviders, StringComparer.OrdinalIgnoreCase);
        var batchWindow = TimeSpan.FromSeconds(Math.Clamp(configuration.BatchWindowSeconds, 5, 3600));
        var aggregateKey = _aggregationKeyFactory.Create(media, mediaEvent.CollectedAt, batchWindow);
        var createdCount = 0;
        var matchedUserCount = 0;
        var accessDeniedCount = 0;
        var assignmentCount = 0;

        foreach (var userGroup in candidateSubscriptions.GroupBy(subscription => subscription.UserId))
        {
            if (!configuration.AllowAllAuthorizedUsers && !allowedUsers.Contains(userGroup.Key))
            {
                continue;
            }

            var matches = _ruleMatcher.Match(userGroup.ToArray(), media);
            if (matches.Count == 0)
            {
                continue;
            }

            matchedUserCount++;

            var access = await _accessPolicy.CanDeliverAsync(
                userGroup.Key,
                media.ItemId,
                cancellationToken).ConfigureAwait(false);
            if (!access.Allowed)
            {
                _logger.LogDebug("Skipped matched {MediaKind} event because delivery access was denied", media.Kind);
                accessDeniedCount++;
                continue;
            }

            var assignments = await ResolveChannelAssignmentsAsync(
                userGroup.Key,
                matches,
                allowedProviders,
                cancellationToken).ConfigureAwait(false);
            foreach (var assignment in assignments)
            {
                assignmentCount++;
                var matchedIds = assignment.Value
                    .Select(subscription => subscription.Id)
                    .Distinct()
                    .Order()
                    .Select(id => id.ToString("D"))
                    .ToArray();
                var delivery = new Delivery
                {
                    Id = Guid.NewGuid(),
                    UserId = userGroup.Key,
                    ItemId = media.ItemId,
                    AggregateKey = aggregateKey,
                    EventType = "ItemAdded",
                    ChannelId = assignment.Key.Id,
                    MatchedSubscriptionsJson = JsonSerializer.Serialize(matchedIds),
                    Status = DeliveryStatus.Pending,
                    AttemptCount = 0,
                    CreatedAt = _timeProvider.GetUtcNow()
                };
                if (await _deliveryRepository.TryCreateAsync(delivery, cancellationToken).ConfigureAwait(false))
                {
                    createdCount++;
                }
            }
        }

        _logger.LogDebug(
            "Processed delayed {MediaKind} event and created {DeliveryCount} durable deliveries",
            media.Kind,
            createdCount);
        if (createdCount > 0)
        {
            return MediaEventHandlingResult.Completed("deliveries_created");
        }

        if (matchedUserCount == 0)
        {
            return MediaEventHandlingResult.Completed("no_matching_subscriptions");
        }

        if (accessDeniedCount == matchedUserCount)
        {
            return MediaEventHandlingResult.Completed("delivery_access_denied");
        }

        return MediaEventHandlingResult.Completed(
            assignmentCount == 0 ? "no_notification_channels" : "deliveries_deduplicated");
    }

    private async Task<IReadOnlyDictionary<NotificationChannel, IReadOnlyList<Subscription>>> ResolveChannelAssignmentsAsync(
        Guid userId,
        IReadOnlyList<Subscription> matches,
        IReadOnlySet<string> allowedProviders,
        CancellationToken cancellationToken)
    {
        var subscriptionIds = matches.Select(subscription => subscription.Id).ToArray();
        var overrides = await _subscriptionRepository.GetChannelOverridesBySubscriptionIdsAsync(
            userId,
            subscriptionIds,
            cancellationToken).ConfigureAwait(false);
        var overrideIds = overrides.Values.SelectMany(ids => ids).Distinct().ToArray();
        var overrideChannels = overrideIds.Length == 0
            ? []
            : await _channelRepository.ListEnabledByIdsAsync(
                userId,
                overrideIds,
                cancellationToken).ConfigureAwait(false);
        var overrideChannelsById = overrideChannels.ToDictionary(channel => channel.Id);
        var defaults = overrides.Values.Any(ids => ids.Count == 0)
            ? await _channelRepository.ListEnabledDefaultsAsync(userId, cancellationToken).ConfigureAwait(false)
            : [];
        var assignments = new Dictionary<Guid, (NotificationChannel Channel, List<Subscription> Subscriptions)>();
        foreach (var subscription in matches)
        {
            var configuredIds = overrides[subscription.Id];
            var channels = configuredIds.Count == 0
                ? defaults
                : configuredIds
                    .Where(overrideChannelsById.ContainsKey)
                    .Select(id => overrideChannelsById[id])
                    .ToArray();

            foreach (var channel in channels.Where(channel => allowedProviders.Contains(channel.Provider)))
            {
                if (!assignments.TryGetValue(channel.Id, out var assignment))
                {
                    assignment = (channel, []);
                    assignments.Add(channel.Id, assignment);
                }

                assignment.Subscriptions.Add(subscription);
            }
        }

        return assignments.Values.ToDictionary(
            assignment => assignment.Channel,
            assignment => (IReadOnlyList<Subscription>)assignment.Subscriptions);
    }

    private static HashSet<Guid> ParseAllowedUsers(IEnumerable<string> values)
    {
        var result = new HashSet<Guid>();
        foreach (var value in values)
        {
            if (Guid.TryParse(value, out var userId))
            {
                result.Add(userId);
            }
        }

        return result;
    }
}
