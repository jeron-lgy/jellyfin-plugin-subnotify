using Jellyfin.Plugin.Subscriptions.Data;
using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Events;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class SqliteSubscriptionDiagnosticsRepositoryTests
{
    [Fact]
    public async Task Get_ReturnsOnlyAggregateOperationalCounters()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var subscriptionRepository = new SqliteSubscriptionRepository(database);
        var channelRepository = new SqliteNotificationChannelRepository(database);
        var deliveryRepository = new SqliteDeliveryRepository(database);
        var subscription = TestData.Subscription(SubscriptionTargetType.Tag, "4K");
        var disabledSubscription = subscription with { Id = Guid.NewGuid(), TargetId = "HDR", TargetName = "HDR", Enabled = false };
        var channel = SqliteNotificationChannelRepositoryTests.CreateChannel();
        await subscriptionRepository.CreateAsync(subscription, CancellationToken.None);
        await subscriptionRepository.CreateAsync(disabledSubscription, CancellationToken.None);
        await channelRepository.CreateAsync(channel, CancellationToken.None);
        await deliveryRepository.TryCreateAsync(new Delivery
        {
            Id = Guid.NewGuid(),
            UserId = TestData.UserId,
            ItemId = TestData.ItemId,
            AggregateKey = "diagnostics-probe",
            EventType = "ItemAdded",
            ChannelId = channel.Id,
            MatchedSubscriptionsJson = "[]",
            Status = DeliveryStatus.Pending,
            AttemptCount = 0,
            CreatedAt = DateTimeOffset.Parse("2026-08-08T00:00:00Z")
        }, CancellationToken.None);
        var eventQueue = new SqliteEventQueue(database, NullLogger<SqliteEventQueue>.Instance);
        Assert.True(eventQueue.TryEnqueue(
            new QueuedMediaEvent(TestData.ItemId, SupportedMediaKind.Movie, DateTimeOffset.Parse("2026-08-08T00:00:00Z")),
            DateTimeOffset.Parse("2026-08-08T00:00:45Z")));

        var snapshot = await new SqliteSubscriptionDiagnosticsRepository(database, TimeProvider.System)
            .GetAsync(CancellationToken.None);

        Assert.Equal(2, snapshot.SubscriptionCount);
        Assert.Equal(1, snapshot.EnabledSubscriptionCount);
        Assert.Equal(1, snapshot.ChannelCount);
        Assert.Equal(1, snapshot.EnabledChannelCount);
        Assert.Equal(1, snapshot.DeliveryCount);
        Assert.Equal(1, snapshot.DeliveriesByStatus[DeliveryStatus.Pending]);
        Assert.Equal(1, snapshot.DueDeliveryCount);
        Assert.Equal(1, snapshot.EventCount);
        Assert.Equal(1, snapshot.EventsByStatus[MediaEventStatus.Pending]);
        Assert.Equal(1, snapshot.DueEventCount);
        Assert.Equal("Movie", snapshot.RecentEvents[0].MediaKind.ToString());
    }
}
