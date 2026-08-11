using Jellyfin.Plugin.Subscriptions.Configuration;
using Jellyfin.Plugin.Subscriptions.Core;
using Jellyfin.Plugin.Subscriptions.Data;
using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Events;
using Jellyfin.Plugin.Subscriptions.Providers;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class DeliveryDispatcherTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-08-08T00:00:00Z");

    [Fact]
    public async Task DispatchBatch_SendsPrivacyFilteredMessageAndMarksDeliverySent()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var provider = new StubProvider();
        var delivery = await SeedAsync(database, PrivacyLevel.HighlyPrivate);
        var dispatcher = CreateDispatcher(database, provider, AccessDecision.Granted());

        Assert.Equal(1, await dispatcher.DispatchBatchAsync(CancellationToken.None));

        var stored = Assert.IsType<Delivery>(await new SqliteDeliveryRepository(database)
            .GetAsync(delivery.Id, CancellationToken.None));
        Assert.Equal(DeliveryStatus.Sent, stored.Status);
        Assert.Equal(1, stored.AttemptCount);
        var sent = Assert.Single(provider.Sent);
        Assert.Equal("我的影院 标签订阅", sent.Title);
        Assert.Equal("你订阅的标签有新内容", sent.Body);
        Assert.Null(sent.ImageUrl);
        Assert.Null(sent.ActionUrl);
    }

    [Fact]
    public async Task DispatchBatch_StandardNotificationSendsOnlyTitleActorsAndAction()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var provider = new StubProvider();
        await SeedAsync(database, PrivacyLevel.Full);
        var dispatcher = CreateDispatcher(database, provider, AccessDecision.Granted());

        Assert.Equal(1, await dispatcher.DispatchBatchAsync(CancellationToken.None));

        var sent = Assert.Single(provider.Sent);
        Assert.Equal("我的影院 标签订阅", sent.Title);
        Assert.Contains("“4K”标签新增了《Sensitive Movie Title》", sent.Body, StringComparison.Ordinal);
        Assert.Contains("演员：Sensitive Actor", sent.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("简介：", sent.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("年份：", sent.Body, StringComparison.Ordinal);
        Assert.Null(sent.ImageUrl);
        Assert.Equal(TestData.Movie().DetailsUrl, sent.ActionUrl);
    }

    [Theory]
    [InlineData(true, DeliveryStatus.Retry, "2026-08-08T00:00:30+00:00")]
    [InlineData(false, DeliveryStatus.Failed, null)]
    public async Task DispatchBatch_ClassifiesProviderFailures(
        bool retryable,
        DeliveryStatus expectedStatus,
        string? expectedRetryAt)
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var delivery = await SeedAsync(database, PrivacyLevel.Private);
        var provider = new StubProvider(new NotificationProviderException("provider_test_failure", retryable));
        var dispatcher = CreateDispatcher(database, provider, AccessDecision.Granted());

        await dispatcher.DispatchBatchAsync(CancellationToken.None);

        var stored = Assert.IsType<Delivery>(await new SqliteDeliveryRepository(database)
            .GetAsync(delivery.Id, CancellationToken.None));
        Assert.Equal(expectedStatus, stored.Status);
        Assert.Equal("provider_test_failure", stored.ErrorSummary);
        Assert.Equal(
            expectedRetryAt is null ? null : DateTimeOffset.Parse(expectedRetryAt),
            stored.NextAttemptAt);
    }

    [Fact]
    public async Task DispatchBatch_UnexpectedProviderExceptionDoesNotLogSecretsOrResponseBody()
    {
        const string secret = "Bearer release-secret-token response-body-sensitive";
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        await SeedAsync(database, PrivacyLevel.Full);
        var logger = new CapturingLogger<DeliveryDispatcher>();
        var dispatcher = CreateDispatcher(
            database,
            new StubProvider(new InvalidOperationException(secret)),
            AccessDecision.Granted(),
            logger);

        Assert.Equal(1, await dispatcher.DispatchBatchAsync(CancellationToken.None));

        var output = string.Join('\n', logger.Messages);
        Assert.Contains(nameof(InvalidOperationException), output, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, output, StringComparison.Ordinal);
        Assert.DoesNotContain("release-secret-token", output, StringComparison.Ordinal);
        Assert.DoesNotContain("response-body-sensitive", output, StringComparison.Ordinal);
    }

    private static DeliveryDispatcher CreateDispatcher(
        SqliteTestDatabase database,
        INotificationProvider provider,
        AccessDecision decision,
        Microsoft.Extensions.Logging.ILogger<DeliveryDispatcher>? logger = null)
    {
        return new DeliveryDispatcher(
            new SqliteDeliveryRepository(database),
            new SqliteNotificationChannelRepository(database),
            new SqliteSubscriptionRepository(database),
            new StubMetadataResolver(TestData.Movie()),
            new StubAccessPolicy(decision),
            new RuleMatcher(),
            new NotificationComposer(),
            new NotificationProviderCatalog([provider]),
            new PassthroughProtector(),
            new StubConfigurationProvider(),
            new FixedTimeProvider(Now),
            logger ?? NullLogger<DeliveryDispatcher>.Instance);
    }

    private static async Task<Delivery> SeedAsync(SqliteTestDatabase database, PrivacyLevel privacyLevel)
    {
        var subscriptionRepository = new SqliteSubscriptionRepository(database);
        var channelRepository = new SqliteNotificationChannelRepository(database);
        var deliveryRepository = new SqliteDeliveryRepository(database);
        var subscription = await subscriptionRepository.CreateAsync(
            TestData.Subscription(SubscriptionTargetType.Tag, "4K"),
            CancellationToken.None);
        var channel = await channelRepository.CreateAsync(
            SqliteNotificationChannelRepositoryTests.CreateChannel() with
            {
                ProtectedConfig = "{\"url\":\"https://example.invalid/hook\"}",
                NotificationSourceName = "我的影院",
                PrivacyLevel = privacyLevel
            },
            CancellationToken.None);
        var delivery = new Delivery
        {
            Id = Guid.NewGuid(),
            UserId = TestData.UserId,
            ItemId = TestData.ItemId,
            AggregateKey = "item:" + TestData.ItemId.ToString("D"),
            EventType = "ItemAdded",
            ChannelId = channel.Id,
            MatchedSubscriptionsJson = $"[\"{subscription.Id:D}\"]",
            Status = DeliveryStatus.Pending,
            AttemptCount = 0,
            CreatedAt = Now
        };
        Assert.True(await deliveryRepository.TryCreateAsync(delivery, CancellationToken.None));
        return delivery;
    }

    private sealed class StubProvider(Exception? failure = null) : INotificationProvider
    {
        public string Key => "generic_webhook";

        public List<ComposedNotification> Sent { get; } = [];

        public Task SendAsync(
            ComposedNotification notification,
            IReadOnlyDictionary<string, string> protectedConfiguration,
            CancellationToken cancellationToken)
        {
            if (failure is not null)
            {
                throw failure;
            }

            Sent.Add(notification);
            return Task.CompletedTask;
        }
    }

    private sealed class PassthroughProtector : IChannelConfigProtector
    {
        public string Protect(string plaintext) => plaintext;

        public string Unprotect(string protectedValue) => protectedValue;
    }

    private sealed class StubMetadataResolver(ResolvedMedia media) : IMetadataResolver
    {
        public Task<ResolvedMedia?> ResolveAsync(
            Guid itemId,
            SupportedMediaKind expectedKind,
            CancellationToken cancellationToken) => Task.FromResult<ResolvedMedia?>(media);
    }

    private sealed class StubAccessPolicy(AccessDecision decision) : IUserMediaAccessPolicy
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
            CancellationToken cancellationToken) => Task.FromResult(decision);
    }

    private sealed class StubConfigurationProvider : ISubscriptionConfigurationProvider
    {
        public SubscriptionRuntimeOptions Current { get; } = new()
        {
            Enabled = true,
            AllowAllAuthorizedUsers = true,
            AllowedUserIds = [],
            AllowedTargetTypes =
            [
                SubscriptionTargetType.Actor,
                SubscriptionTargetType.Library,
                SubscriptionTargetType.Tag
            ],
            AllowedProviders = ["generic_webhook"],
            MetadataDelaySeconds = 45,
            MaxMetadataAttempts = 6,
            BatchWindowSeconds = 60,
            MaxDeliveryAttempts = 3,
            MaxSubscriptionsPerUser = 250,
            EnableWebEnhancer = false,
            WebRootPath = string.Empty
        };
    }

    private sealed class FixedTimeProvider(DateTimeOffset value) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => value;
    }
}
