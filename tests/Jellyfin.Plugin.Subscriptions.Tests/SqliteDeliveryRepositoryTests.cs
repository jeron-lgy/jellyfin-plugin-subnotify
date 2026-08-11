using Jellyfin.Plugin.Subscriptions.Data;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class SqliteDeliveryRepositoryTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-08-08T00:00:00Z");

    [Fact]
    public async Task TryCreate_UsesDatabaseIdempotencyConstraint()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var channel = await CreateChannelAsync(database);
        var repository = new SqliteDeliveryRepository(database);
        var first = CreateDelivery(channel.Id);
        var duplicate = first with { Id = Guid.NewGuid() };

        Assert.True(await repository.TryCreateAsync(first, CancellationToken.None));
        Assert.False(await repository.TryCreateAsync(duplicate, CancellationToken.None));
    }

    [Fact]
    public async Task ConcurrentLeases_ReturnEveryDeliveryAtMostOnce()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var channel = await CreateChannelAsync(database);
        var repository = new SqliteDeliveryRepository(database);
        const int deliveryCount = 24;
        for (var index = 0; index < deliveryCount; index++)
        {
            var itemId = Guid.NewGuid();
            Assert.True(await repository.TryCreateAsync(
                CreateDelivery(channel.Id) with
                {
                    Id = Guid.NewGuid(),
                    ItemId = itemId,
                    AggregateKey = "item:" + itemId.ToString("N")
                },
                CancellationToken.None));
        }

        var leases = await Task.WhenAll(Enumerable.Range(0, 4).Select(
            _ => new SqliteDeliveryRepository(database).LeaseDueAsync(
                10,
                Now,
                TimeSpan.FromMinutes(5),
                3,
                CancellationToken.None)));
        var leased = leases.SelectMany(batch => batch).ToArray();

        Assert.Equal(deliveryCount, leased.Length);
        Assert.Equal(deliveryCount, leased.Select(delivery => delivery.Id).Distinct().Count());
        Assert.All(leased, delivery => Assert.Equal(1, delivery.AttemptCount));
    }

    [Fact]
    public async Task LeaseAndFailure_EnforcesRetryTimeAndMaximumAttempts()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var channel = await CreateChannelAsync(database);
        var repository = new SqliteDeliveryRepository(database);
        var delivery = CreateDelivery(channel.Id);
        await repository.TryCreateAsync(delivery, CancellationToken.None);

        var firstLease = Assert.Single(await repository.LeaseDueAsync(
            10,
            Now,
            TimeSpan.FromMinutes(5),
            2,
            CancellationToken.None));
        Assert.Equal(DeliveryStatus.Sending, firstLease.Status);
        Assert.Equal(1, firstLease.AttemptCount);
        Assert.Equal(Now.AddMinutes(5), firstLease.LeaseExpiresAt);
        Assert.Empty(await repository.LeaseDueAsync(10, Now.AddMinutes(1), TimeSpan.FromMinutes(5), 2, CancellationToken.None));

        var retryAt = Now.AddMinutes(2);
        Assert.Equal(
            DeliveryStatus.Retry,
            await repository.MarkFailedAttemptAsync(
                delivery.Id,
                2,
                retryAt,
                "temporary_failure",
                CancellationToken.None));
        Assert.Empty(await repository.LeaseDueAsync(10, retryAt.AddSeconds(-1), TimeSpan.FromMinutes(5), 2, CancellationToken.None));

        var secondLease = Assert.Single(await repository.LeaseDueAsync(
            10,
            retryAt,
            TimeSpan.FromMinutes(5),
            2,
            CancellationToken.None));
        Assert.Equal(2, secondLease.AttemptCount);
        Assert.Equal(
            DeliveryStatus.Failed,
            await repository.MarkFailedAttemptAsync(
                delivery.Id,
                2,
                retryAt.AddMinutes(2),
                "permanent_failure",
                CancellationToken.None));
        Assert.Empty(await repository.LeaseDueAsync(10, retryAt.AddHours(1), TimeSpan.FromMinutes(5), 2, CancellationToken.None));
    }

    [Fact]
    public async Task LeaseDue_RecoversExpiredLeaseWithoutExceedingAttemptLimit()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var channel = await CreateChannelAsync(database);
        var repository = new SqliteDeliveryRepository(database);
        var delivery = CreateDelivery(channel.Id);
        await repository.TryCreateAsync(delivery, CancellationToken.None);

        Assert.Single(await repository.LeaseDueAsync(10, Now, TimeSpan.FromMinutes(1), 1, CancellationToken.None));

        Assert.Empty(await repository.LeaseDueAsync(
            10,
            Now.AddMinutes(2),
            TimeSpan.FromMinutes(1),
            1,
            CancellationToken.None));
    }

    [Fact]
    public async Task MarkSent_OnlyTransitionsLeasedDelivery()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var channel = await CreateChannelAsync(database);
        var repository = new SqliteDeliveryRepository(database);
        var delivery = CreateDelivery(channel.Id);
        await repository.TryCreateAsync(delivery, CancellationToken.None);

        Assert.False(await repository.MarkSentAsync(delivery.Id, Now, CancellationToken.None));
        Assert.Single(await repository.LeaseDueAsync(10, Now, TimeSpan.FromMinutes(5), 3, CancellationToken.None));
        Assert.True(await repository.MarkSentAsync(delivery.Id, Now.AddSeconds(1), CancellationToken.None));
        Assert.False(await repository.MarkSentAsync(delivery.Id, Now.AddSeconds(2), CancellationToken.None));
    }

    [Fact]
    public async Task HistoryAndRetry_AreRestrictedToTheOwningUserAndTerminalState()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var channel = await CreateChannelAsync(database);
        var repository = new SqliteDeliveryRepository(database);
        var delivery = CreateDelivery(channel.Id);
        await repository.TryCreateAsync(delivery, CancellationToken.None);

        Assert.False(await repository.RetryAsync(
            TestData.UserId,
            delivery.Id,
            Now,
            CancellationToken.None));
        Assert.Single(await repository.LeaseDueAsync(
            10,
            Now,
            TimeSpan.FromMinutes(1),
            1,
            CancellationToken.None));
        Assert.Equal(DeliveryStatus.Failed, await repository.MarkFailedAttemptAsync(
            delivery.Id,
            1,
            Now.AddMinutes(1),
            "provider_failure",
            CancellationToken.None));

        var history = Assert.Single(await repository.ListForUserAsync(
            TestData.UserId,
            10,
            0,
            CancellationToken.None));
        Assert.Equal(DeliveryStatus.Failed, history.Status);
        Assert.Equal("provider_failure", history.ErrorCode);
        Assert.Empty(await repository.ListForUserAsync(Guid.NewGuid(), 10, 0, CancellationToken.None));
        Assert.False(await repository.RetryAsync(
            Guid.NewGuid(),
            delivery.Id,
            Now.AddMinutes(2),
            CancellationToken.None));
        Assert.True(await repository.RetryAsync(
            TestData.UserId,
            delivery.Id,
            Now.AddMinutes(2),
            CancellationToken.None));
    }

    [Fact]
    public async Task History_UsesStableDescendingOffsetPages()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var channel = await CreateChannelAsync(database);
        var repository = new SqliteDeliveryRepository(database);
        for (var index = 0; index < 5; index++)
        {
            var itemId = Guid.NewGuid();
            var delivery = CreateDelivery(channel.Id) with
            {
                Id = Guid.NewGuid(),
                ItemId = itemId,
                AggregateKey = "item:" + itemId.ToString("N"),
                CreatedAt = Now.AddMinutes(index)
            };
            Assert.True(await repository.TryCreateAsync(delivery, CancellationToken.None));
        }

        var firstPage = await repository.ListForUserAsync(TestData.UserId, 2, 0, CancellationToken.None);
        var secondPage = await repository.ListForUserAsync(TestData.UserId, 2, 2, CancellationToken.None);
        var lastPage = await repository.ListForUserAsync(TestData.UserId, 2, 4, CancellationToken.None);

        Assert.Equal([Now.AddMinutes(4), Now.AddMinutes(3)], firstPage.Select(item => item.CreatedAt));
        Assert.Equal([Now.AddMinutes(2), Now.AddMinutes(1)], secondPage.Select(item => item.CreatedAt));
        Assert.Equal(Now, Assert.Single(lastPage).CreatedAt);
    }

    private static async Task<NotificationChannel> CreateChannelAsync(SqliteTestDatabase database)
    {
        var channel = SqliteNotificationChannelRepositoryTests.CreateChannel();
        var repository = new SqliteNotificationChannelRepository(database);
        return await repository.CreateAsync(channel, CancellationToken.None);
    }

    private static Delivery CreateDelivery(Guid channelId) => new()
    {
        Id = Guid.NewGuid(),
        UserId = TestData.UserId,
        ItemId = TestData.ItemId,
        AggregateKey = "item:" + TestData.ItemId.ToString("N"),
        EventType = "ItemAdded",
        ChannelId = channelId,
        MatchedSubscriptionsJson = "[]",
        Status = DeliveryStatus.Pending,
        AttemptCount = 0,
        CreatedAt = Now
    };
}
