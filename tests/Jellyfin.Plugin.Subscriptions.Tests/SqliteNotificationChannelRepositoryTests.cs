using Jellyfin.Plugin.Subscriptions.Data;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class SqliteNotificationChannelRepositoryTests
{
    [Fact]
    public async Task Repository_EnforcesUserOwnershipAndPersistsOnlyProtectedConfig()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var repository = new SqliteNotificationChannelRepository(database);
        var channel = CreateChannel();

        await repository.CreateAsync(channel, CancellationToken.None);

        var owned = await repository.GetAsync(TestData.UserId, channel.Id, CancellationToken.None);
        var otherUser = await repository.GetAsync(Guid.NewGuid(), channel.Id, CancellationToken.None);
        Assert.NotNull(owned);
        Assert.Equal("protected-value", owned.ProtectedConfig);
        Assert.Equal(NotificationSource.DefaultName, owned.NotificationSourceName);
        Assert.Null(otherUser);
        Assert.False(await repository.DeleteAsync(Guid.NewGuid(), channel.Id, CancellationToken.None));
        Assert.True(await repository.DeleteAsync(TestData.UserId, channel.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Delete_ScrubsChannelAndPreservesReferencedDeliveryHistory()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var repository = new SqliteNotificationChannelRepository(database);
        var channel = await repository.CreateAsync(CreateChannel(), CancellationToken.None);
        var deliveryRepository = new SqliteDeliveryRepository(database);
        var delivery = new Delivery
        {
            Id = Guid.NewGuid(),
            UserId = TestData.UserId,
            ItemId = TestData.ItemId,
            AggregateKey = "item:" + TestData.ItemId.ToString("D"),
            EventType = "ItemAdded",
            ChannelId = channel.Id,
            MatchedSubscriptionsJson = "[]",
            Status = DeliveryStatus.Pending,
            CreatedAt = DateTimeOffset.Parse("2026-08-08T00:00:00Z")
        };
        Assert.True(await deliveryRepository.TryCreateAsync(delivery, CancellationToken.None));

        Assert.True(await repository.DeleteAsync(TestData.UserId, channel.Id, CancellationToken.None));

        Assert.Null(await repository.GetAsync(TestData.UserId, channel.Id, CancellationToken.None));
        Assert.Empty(await repository.ListAsync(TestData.UserId, CancellationToken.None));
        Assert.NotNull(await deliveryRepository.GetAsync(delivery.Id, CancellationToken.None));
        await using var connection = await database.OpenAsync(CancellationToken.None);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT enabled, is_default, protected_config, config_hint, deleted_at
              FROM notification_channels
             WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$id", channel.Id.ToString("D"));
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(0L, reader.GetInt64(0));
        Assert.Equal(0L, reader.GetInt64(1));
        Assert.Equal(string.Empty, reader.GetString(2));
        Assert.True(reader.IsDBNull(3));
        Assert.False(reader.IsDBNull(4));
    }

    [Fact]
    public async Task Update_ChangesOwnedChannelAndRejectsOtherUser()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var repository = new SqliteNotificationChannelRepository(database);
        var channel = await repository.CreateAsync(CreateChannel(), CancellationToken.None);
        var updated = channel with
        {
            Name = "Updated Webhook",
            NotificationSourceName = "家庭影院",
            ProtectedConfig = "replacement-protected-value",
            ConfigHint = "https://updated.example.invalid",
            PrivacyLevel = PrivacyLevel.Private,
            Enabled = false,
            IsDefault = false,
            UpdatedAt = channel.UpdatedAt.AddMinutes(1)
        };

        Assert.False(await repository.UpdateAsync(Guid.NewGuid(), updated, CancellationToken.None));
        Assert.True(await repository.UpdateAsync(TestData.UserId, updated, CancellationToken.None));

        var persisted = await repository.GetAsync(TestData.UserId, channel.Id, CancellationToken.None);
        Assert.NotNull(persisted);
        Assert.Equal(updated.Name, persisted.Name);
        Assert.Equal(updated.NotificationSourceName, persisted.NotificationSourceName);
        Assert.Equal(updated.ProtectedConfig, persisted.ProtectedConfig);
        Assert.Equal(updated.ConfigHint, persisted.ConfigHint);
        Assert.Equal(updated.PrivacyLevel, persisted.PrivacyLevel);
        Assert.False(persisted.Enabled);
        Assert.False(persisted.IsDefault);
    }

    [Fact]
    public async Task RecordHealth_PersistsSafeSuccessAndFailureStateForOwnerOnly()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var repository = new SqliteNotificationChannelRepository(database);
        var channel = await repository.CreateAsync(CreateChannel(), CancellationToken.None);
        var failedAt = DateTimeOffset.Parse("2026-08-08T00:01:00Z");
        var succeededAt = failedAt.AddMinutes(1);

        Assert.False(await repository.RecordHealthAsync(
            Guid.NewGuid(),
            channel.Id,
            succeeded: false,
            isTest: true,
            attemptedAt: failedAt,
            errorCode: "pushplus_code_903",
            cancellationToken: CancellationToken.None));
        Assert.True(await repository.RecordHealthAsync(
            TestData.UserId,
            channel.Id,
            succeeded: false,
            isTest: true,
            attemptedAt: failedAt,
            errorCode: "pushplus_code_903",
            cancellationToken: CancellationToken.None));

        var failed = Assert.IsType<NotificationChannel>(await repository.GetAsync(
            TestData.UserId,
            channel.Id,
            CancellationToken.None));
        Assert.Equal(failedAt, failed.LastTestAt);
        Assert.Equal(failedAt, failed.LastFailureAt);
        Assert.Equal("pushplus_code_903", failed.LastErrorCode);

        Assert.True(await repository.RecordHealthAsync(
            TestData.UserId,
            channel.Id,
            succeeded: true,
            isTest: false,
            attemptedAt: succeededAt,
            errorCode: null,
            cancellationToken: CancellationToken.None));
        var healthy = Assert.IsType<NotificationChannel>(await repository.GetAsync(
            TestData.UserId,
            channel.Id,
            CancellationToken.None));
        Assert.Equal(failedAt, healthy.LastTestAt);
        Assert.Equal(succeededAt, healthy.LastSuccessAt);
        Assert.Equal(failedAt, healthy.LastFailureAt);
        Assert.Null(healthy.LastErrorCode);
    }

    internal static NotificationChannel CreateChannel()
    {
        var now = DateTimeOffset.Parse("2026-08-08T00:00:00Z");
        return new NotificationChannel
        {
            Id = Guid.NewGuid(),
            UserId = TestData.UserId,
            Name = "Private Webhook",
            Provider = "generic_webhook",
            ProtectedConfig = "protected-value",
            ConfigHint = "https://example.invalid/…",
            PrivacyLevel = PrivacyLevel.HighlyPrivate,
            Enabled = true,
            IsDefault = true,
            CreatedAt = now,
            UpdatedAt = now
        };
    }
}
