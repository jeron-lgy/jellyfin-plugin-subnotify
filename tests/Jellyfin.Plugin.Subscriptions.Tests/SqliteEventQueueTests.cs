using Jellyfin.Plugin.Subscriptions.Data;
using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Events;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class SqliteEventQueueTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-08-09T00:00:00Z");

    [Fact]
    public async Task Enqueue_IsDurableDelayedAndIdempotent()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var queue = CreateQueue(database);
        var mediaEvent = new QueuedMediaEvent(TestData.ItemId, SupportedMediaKind.Movie, Now);

        Assert.True(queue.TryEnqueue(mediaEvent, Now.AddSeconds(45)));
        Assert.True(queue.TryEnqueue(mediaEvent, Now.AddSeconds(45)));
        Assert.Empty(await queue.LeaseDueAsync(10, Now, TimeSpan.FromMinutes(1), 3, CancellationToken.None));

        var leased = Assert.Single(await queue.LeaseDueAsync(
            10,
            Now.AddSeconds(45),
            TimeSpan.FromMinutes(1),
            3,
            CancellationToken.None));
        Assert.Equal(TestData.ItemId, leased.ItemId);
        Assert.Equal(1, leased.AttemptCount);

        Assert.True(await queue.MarkCompletedAsync(
            leased.EventId,
            Now.AddSeconds(46),
            "deliveries_created",
            CancellationToken.None));
        Assert.Empty(await queue.LeaseDueAsync(
            10,
            Now.AddMinutes(2),
            TimeSpan.FromMinutes(1),
            3,
            CancellationToken.None));

        var persisted = await ReadStateAsync(database);
        Assert.Equal(MediaEventStatus.Completed, persisted.Status);
        Assert.Equal("deliveries_created", persisted.OutcomeCode);
        Assert.Equal(1, await queue.PruneTerminalBeforeAsync(
            Now.AddMinutes(1),
            CancellationToken.None));

        Assert.True(queue.TryEnqueue(mediaEvent with { CollectedAt = Now.AddMinutes(3) }, Now.AddMinutes(3)));
        Assert.Single(await queue.LeaseDueAsync(
            10,
            Now.AddMinutes(3),
            TimeSpan.FromMinutes(1),
            3,
            CancellationToken.None));
    }

    [Fact]
    public async Task FailedAttempt_RetriesAndBecomesTerminalAtMaximumAttempts()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var queue = CreateQueue(database);
        Assert.True(queue.TryEnqueue(
            new QueuedMediaEvent(TestData.ItemId, SupportedMediaKind.Movie, Now),
            Now));

        var first = Assert.Single(await queue.LeaseDueAsync(
            10,
            Now,
            TimeSpan.FromMinutes(1),
            2,
            CancellationToken.None));
        Assert.Equal(MediaEventStatus.Retry, await queue.MarkFailedAttemptAsync(
            first.EventId,
            2,
            Now.AddSeconds(30),
            Now,
            "metadata_unavailable",
            CancellationToken.None));

        var second = Assert.Single(await queue.LeaseDueAsync(
            10,
            Now.AddSeconds(30),
            TimeSpan.FromMinutes(1),
            2,
            CancellationToken.None));
        Assert.Equal(2, second.AttemptCount);
        Assert.Equal(MediaEventStatus.Failed, await queue.MarkFailedAttemptAsync(
            second.EventId,
            2,
            Now.AddMinutes(2),
            Now.AddSeconds(30),
            "metadata_unavailable",
            CancellationToken.None));

        var persisted = await ReadStateAsync(database);
        Assert.Equal(MediaEventStatus.Failed, persisted.Status);
        Assert.Equal(2, persisted.AttemptCount);
        Assert.Equal("metadata_unavailable", persisted.OutcomeCode);
    }

    [Fact]
    public async Task LeaseDue_RecoversExpiredProcessingLease()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var queue = CreateQueue(database);
        Assert.True(queue.TryEnqueue(
            new QueuedMediaEvent(TestData.ItemId, SupportedMediaKind.Episode, Now),
            Now));

        var first = Assert.Single(await queue.LeaseDueAsync(
            10,
            Now,
            TimeSpan.FromSeconds(30),
            3,
            CancellationToken.None));
        var recovered = Assert.Single(await queue.LeaseDueAsync(
            10,
            Now.AddSeconds(31),
            TimeSpan.FromSeconds(30),
            3,
            CancellationToken.None));

        Assert.Equal(first.EventId, recovered.EventId);
        Assert.Equal(2, recovered.AttemptCount);
    }

    private static SqliteEventQueue CreateQueue(SqliteTestDatabase database) =>
        new(database, NullLogger<SqliteEventQueue>.Instance);

    private static async Task<(MediaEventStatus Status, int AttemptCount, string? OutcomeCode)> ReadStateAsync(
        SqliteTestDatabase database)
    {
        await using var connection = await database.OpenAsync(CancellationToken.None);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT status, attempt_count, outcome_code FROM media_event_inbox LIMIT 1;";
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (
            (MediaEventStatus)reader.GetInt32(0),
            reader.GetInt32(1),
            reader.IsDBNull(2) ? null : reader.GetString(2));
    }
}
