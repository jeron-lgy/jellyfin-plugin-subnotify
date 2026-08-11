using System.Text.Json;
using Jellyfin.Plugin.Subscriptions.Configuration;
using Jellyfin.Plugin.Subscriptions.Core;
using Jellyfin.Plugin.Subscriptions.Data;
using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Events;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class SubscriptionPipelineHandlerTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-08-08T00:00:00Z");

    [Fact]
    public async Task HandleAsync_RoutesEachMatchToItsDefaultOrOverrideChannel()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var subscriptions = new SqliteSubscriptionRepository(database);
        var channels = new SqliteNotificationChannelRepository(database);
        var deliveries = new SqliteDeliveryRepository(database);
        var defaultChannel = await channels.CreateAsync(CreateChannel(isDefault: true), CancellationToken.None);
        var overrideChannel = await channels.CreateAsync(CreateChannel(isDefault: false), CancellationToken.None);
        var librarySubscription = await subscriptions.CreateAsync(
            TestData.Subscription(SubscriptionTargetType.Library, TestData.LibraryId.ToString("D")),
            CancellationToken.None);
        var tagSubscription = await subscriptions.CreateAsync(
            TestData.Subscription(SubscriptionTargetType.Tag, "4K"),
            CancellationToken.None);
        Assert.True(await subscriptions.SetChannelOverridesAsync(
            TestData.UserId,
            tagSubscription.Id,
            [overrideChannel.Id],
            CancellationToken.None));
        var handler = CreateHandler(database, TestData.Movie(), AccessDecision.Granted());

        var result = await handler.HandleAsync(CreateEvent(SupportedMediaKind.Movie), CancellationToken.None);

        Assert.Equal("deliveries_created", result.OutcomeCode);
        var leased = await deliveries.LeaseDueAsync(10, Now, TimeSpan.FromMinutes(1), 3, CancellationToken.None);
        Assert.Equal(2, leased.Count);
        var defaultDelivery = Assert.Single(leased, delivery => delivery.ChannelId == defaultChannel.Id);
        var overrideDelivery = Assert.Single(leased, delivery => delivery.ChannelId == overrideChannel.Id);
        Assert.Equal([librarySubscription.Id.ToString("D")], ReadMatchedIds(defaultDelivery));
        Assert.Equal([tagSubscription.Id.ToString("D")], ReadMatchedIds(overrideDelivery));
    }

    [Fact]
    public async Task HandleAsync_DeduplicatesEpisodesBySeriesAndBatchWindow()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var subscriptions = new SqliteSubscriptionRepository(database);
        var channels = new SqliteNotificationChannelRepository(database);
        var deliveries = new SqliteDeliveryRepository(database);
        await channels.CreateAsync(CreateChannel(isDefault: true), CancellationToken.None);
        await subscriptions.CreateAsync(
            TestData.Subscription(SubscriptionTargetType.Tag, "4K"),
            CancellationToken.None);
        var seriesId = Guid.Parse("66666666-6666-6666-6666-666666666666");
        var episode = TestData.Movie() with
        {
            Kind = SupportedMediaKind.Episode,
            SeriesId = seriesId,
            SeriesName = "Sensitive Series"
        };
        var handler = CreateHandler(database, episode, AccessDecision.Granted());

        await handler.HandleAsync(CreateEvent(SupportedMediaKind.Episode), CancellationToken.None);
        await handler.HandleAsync(CreateEvent(SupportedMediaKind.Episode), CancellationToken.None);

        var delivery = Assert.Single(await deliveries.LeaseDueAsync(
            10,
            Now,
            TimeSpan.FromMinutes(1),
            3,
            CancellationToken.None));
        Assert.Equal(episode.ItemId, delivery.ItemId);
        Assert.StartsWith($"series:{seriesId:D}:window:", delivery.AggregateKey, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HandleAsync_FailsClosedWhenDeliveryAccessIsDenied()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var subscriptions = new SqliteSubscriptionRepository(database);
        var channels = new SqliteNotificationChannelRepository(database);
        var deliveries = new SqliteDeliveryRepository(database);
        await channels.CreateAsync(CreateChannel(isDefault: true), CancellationToken.None);
        await subscriptions.CreateAsync(
            TestData.Subscription(SubscriptionTargetType.Tag, "4K"),
            CancellationToken.None);
        var handler = CreateHandler(database, TestData.Movie(), AccessDecision.Denied("item_hidden"));

        var result = await handler.HandleAsync(CreateEvent(SupportedMediaKind.Movie), CancellationToken.None);

        Assert.Equal("delivery_access_denied", result.OutcomeCode);
        Assert.Empty(await deliveries.LeaseDueAsync(10, Now, TimeSpan.FromMinutes(1), 3, CancellationToken.None));
    }

    [Fact]
    public async Task HandleAsync_RequestsCompensationWhenMetadataIsUnavailable()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var handler = CreateHandler(database, null, AccessDecision.Granted());

        var result = await handler.HandleAsync(CreateEvent(SupportedMediaKind.Movie), CancellationToken.None);

        Assert.True(result.Retryable);
        Assert.Equal("metadata_unavailable", result.OutcomeCode);
    }

    private static SubscriptionPipelineHandler CreateHandler(
        SqliteTestDatabase database,
        ResolvedMedia? media,
        AccessDecision deliveryDecision)
    {
        var configuration = new SubscriptionRuntimeOptions
        {
            Enabled = true,
            AllowAllAuthorizedUsers = true,
            AllowedTargetTypes =
            [
                SubscriptionTargetType.Actor,
                SubscriptionTargetType.Library,
                SubscriptionTargetType.Tag
            ],
            AllowedProviders = ["generic_webhook"],
            AllowedUserIds = [],
            MetadataDelaySeconds = 45,
            MaxMetadataAttempts = 6,
            BatchWindowSeconds = 60,
            MaxDeliveryAttempts = 3,
            MaxSubscriptionsPerUser = 250,
            EnableWebEnhancer = false,
            WebRootPath = string.Empty
        };
        return new SubscriptionPipelineHandler(
            new StubMetadataResolver(media),
            new SqliteSubscriptionRepository(database),
            new SqliteNotificationChannelRepository(database),
            new SqliteDeliveryRepository(database),
            new RuleMatcher(),
            new AggregationKeyFactory(),
            new StubAccessPolicy(deliveryDecision),
            new StubConfigurationProvider(configuration),
            new FixedTimeProvider(Now),
            NullLogger<SubscriptionPipelineHandler>.Instance);
    }

    private static NotificationChannel CreateChannel(bool isDefault) => new()
    {
        Id = Guid.NewGuid(),
        UserId = TestData.UserId,
        Name = isDefault ? "Default" : "Override",
        Provider = "generic_webhook",
        ProtectedConfig = "protected-value",
        PrivacyLevel = PrivacyLevel.HighlyPrivate,
        Enabled = true,
        IsDefault = isDefault,
        CreatedAt = Now,
        UpdatedAt = Now
    };

    private static QueuedMediaEvent CreateEvent(SupportedMediaKind kind) =>
        new(TestData.ItemId, kind, Now);

    private static string[] ReadMatchedIds(Delivery delivery) =>
        JsonSerializer.Deserialize<string[]>(delivery.MatchedSubscriptionsJson) ?? [];

    private sealed class StubMetadataResolver(ResolvedMedia? media) : IMetadataResolver
    {
        public Task<ResolvedMedia?> ResolveAsync(
            Guid itemId,
            SupportedMediaKind expectedKind,
            CancellationToken cancellationToken) => Task.FromResult<ResolvedMedia?>(media);
    }

    private sealed class StubAccessPolicy(AccessDecision deliveryDecision) : IUserMediaAccessPolicy
    {
        public bool IsReady => true;

        public Task<AccessDecision> CanCreateSubscriptionAsync(
            Guid userId,
            SubscriptionTargetType targetType,
            string targetId,
            SubscriptionScopeType scopeType,
            Guid? scopeLibraryId,
            CancellationToken cancellationToken) => Task.FromResult(AccessDecision.Granted());

        public Task<AccessDecision> CanDeliverAsync(
            Guid userId,
            Guid itemId,
            CancellationToken cancellationToken) => Task.FromResult(deliveryDecision);
    }

    private sealed class StubConfigurationProvider(SubscriptionRuntimeOptions configuration)
        : ISubscriptionConfigurationProvider
    {
        public SubscriptionRuntimeOptions? Current => configuration;
    }

    private sealed class FixedTimeProvider(DateTimeOffset value) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => value;
    }
}
