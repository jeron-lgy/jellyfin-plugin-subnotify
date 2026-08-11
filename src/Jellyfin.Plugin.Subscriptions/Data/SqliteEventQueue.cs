using System.Globalization;
using Jellyfin.Plugin.Subscriptions.Events;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Subscriptions.Data;

/// <summary>SQLite-backed ItemAdded inbox with idempotent capture and processing leases.</summary>
public sealed class SqliteEventQueue : IEventQueue
{
    private const string SelectColumns = """
        id, item_id, media_kind, collected_at, attempt_count
        """;

    private readonly ISubscriptionDbConnectionFactory _connectionFactory;
    private readonly ILogger<SqliteEventQueue> _logger;

    /// <summary>Initializes the durable event inbox.</summary>
    public SqliteEventQueue(
        ISubscriptionDbConnectionFactory connectionFactory,
        ILogger<SqliteEventQueue> logger)
    {
        _connectionFactory = connectionFactory;
        _logger = logger;
    }

    /// <inheritdoc />
    public bool TryEnqueue(QueuedMediaEvent mediaEvent, DateTimeOffset processAfter)
    {
        try
        {
            using var connection = _connectionFactory.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT OR IGNORE INTO media_event_inbox(
                    id, item_id, media_kind, status, attempt_count, collected_at,
                    next_attempt_at, lease_expires_at, completed_at, outcome_code)
                VALUES(
                    $id, $itemId, $mediaKind, $pending, 0, $collectedAt,
                    $nextAttemptAt, NULL, NULL, NULL);
                """;
            command.Parameters.AddWithValue("$id", Guid.NewGuid().ToString("D"));
            command.Parameters.AddWithValue("$itemId", mediaEvent.ItemId.ToString("D"));
            command.Parameters.AddWithValue("$mediaKind", (int)mediaEvent.Kind);
            command.Parameters.AddWithValue("$pending", (int)MediaEventStatus.Pending);
            command.Parameters.AddWithValue("$collectedAt", FormatUtc(mediaEvent.CollectedAt));
            command.Parameters.AddWithValue("$nextAttemptAt", FormatUtc(processAfter));
            command.ExecuteNonQuery();
            return true;
        }
        catch (SqliteException exception)
        {
            _logger.LogError(
                "Failed to persist ItemAdded event with SQLite error code {SqliteErrorCode}; media metadata was not logged",
                exception.SqliteErrorCode);
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DurableMediaEvent>> LeaseDueAsync(
        int limit,
        DateTimeOffset now,
        TimeSpan leaseDuration,
        int maximumAttempts,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, 100);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumAttempts, 1);
        if (leaseDuration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(leaseDuration));
        }

        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = connection.BeginTransaction(deferred: false);
        var nowText = FormatUtc(now);

        await using (var recoveryCommand = connection.CreateCommand())
        {
            recoveryCommand.Transaction = transaction;
            recoveryCommand.CommandText = """
                UPDATE media_event_inbox
                   SET status = CASE WHEN attempt_count >= $maximumAttempts THEN $failed ELSE $retry END,
                       next_attempt_at = $now,
                       lease_expires_at = NULL,
                       completed_at = CASE WHEN attempt_count >= $maximumAttempts THEN $now ELSE NULL END,
                       outcome_code = 'processing_lease_expired'
                 WHERE status = $processing
                   AND lease_expires_at IS NOT NULL
                   AND lease_expires_at <= $now;
                """;
            recoveryCommand.Parameters.AddWithValue("$retry", (int)MediaEventStatus.Retry);
            recoveryCommand.Parameters.AddWithValue("$failed", (int)MediaEventStatus.Failed);
            recoveryCommand.Parameters.AddWithValue("$processing", (int)MediaEventStatus.Processing);
            recoveryCommand.Parameters.AddWithValue("$maximumAttempts", maximumAttempts);
            recoveryCommand.Parameters.AddWithValue("$now", nowText);
            await recoveryCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        var eventIds = new List<Guid>(limit);
        await using (var selectCommand = connection.CreateCommand())
        {
            selectCommand.Transaction = transaction;
            selectCommand.CommandText = """
                SELECT id
                  FROM media_event_inbox
                 WHERE (status = $pending OR status = $retry)
                   AND attempt_count < $maximumAttempts
                   AND next_attempt_at <= $now
                 ORDER BY next_attempt_at, collected_at, id
                 LIMIT $limit;
                """;
            selectCommand.Parameters.AddWithValue("$pending", (int)MediaEventStatus.Pending);
            selectCommand.Parameters.AddWithValue("$retry", (int)MediaEventStatus.Retry);
            selectCommand.Parameters.AddWithValue("$maximumAttempts", maximumAttempts);
            selectCommand.Parameters.AddWithValue("$now", nowText);
            selectCommand.Parameters.AddWithValue("$limit", limit);
            await using var reader = await selectCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                eventIds.Add(Guid.Parse(reader.GetString(0)));
            }
        }

        if (eventIds.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return [];
        }

        var parameterNames = eventIds.Select((_, index) => "$id" + index).ToArray();
        await using (var leaseCommand = connection.CreateCommand())
        {
            leaseCommand.Transaction = transaction;
            leaseCommand.CommandText = $"""
                UPDATE media_event_inbox
                   SET status = $processing,
                       attempt_count = attempt_count + 1,
                       lease_expires_at = $leaseExpiresAt,
                       completed_at = NULL,
                       outcome_code = NULL
                 WHERE id IN ({string.Join(", ", parameterNames)});
                """;
            leaseCommand.Parameters.AddWithValue("$processing", (int)MediaEventStatus.Processing);
            leaseCommand.Parameters.AddWithValue("$leaseExpiresAt", FormatUtc(now + leaseDuration));
            AddIds(leaseCommand, parameterNames, eventIds);
            await leaseCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        var leased = new List<DurableMediaEvent>(eventIds.Count);
        await using (var readCommand = connection.CreateCommand())
        {
            readCommand.Transaction = transaction;
            readCommand.CommandText = $"""
                SELECT {SelectColumns}
                  FROM media_event_inbox
                 WHERE id IN ({string.Join(", ", parameterNames)})
                 ORDER BY collected_at, id;
                """;
            AddIds(readCommand, parameterNames, eventIds);
            await using var reader = await readCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                leased.Add(new DurableMediaEvent(
                    Guid.Parse(reader.GetString(0)),
                    Guid.Parse(reader.GetString(1)),
                    (Domain.SupportedMediaKind)reader.GetInt32(2),
                    ParseUtc(reader.GetString(3)),
                    reader.GetInt32(4)));
            }
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return leased;
    }

    /// <inheritdoc />
    public async Task<bool> MarkCompletedAsync(
        Guid eventId,
        DateTimeOffset completedAt,
        string outcomeCode,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outcomeCode);
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE media_event_inbox
               SET status = $completed,
                   completed_at = $completedAt,
                   next_attempt_at = $completedAt,
                   lease_expires_at = NULL,
                   outcome_code = $outcomeCode
             WHERE id = $id AND status = $processing;
            """;
        command.Parameters.AddWithValue("$completed", (int)MediaEventStatus.Completed);
        command.Parameters.AddWithValue("$processing", (int)MediaEventStatus.Processing);
        command.Parameters.AddWithValue("$completedAt", FormatUtc(completedAt));
        command.Parameters.AddWithValue("$outcomeCode", LimitCode(outcomeCode));
        command.Parameters.AddWithValue("$id", eventId.ToString("D"));
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
    }

    /// <inheritdoc />
    public async Task<MediaEventStatus?> MarkFailedAttemptAsync(
        Guid eventId,
        int maximumAttempts,
        DateTimeOffset nextAttemptAt,
        DateTimeOffset failedAt,
        string errorCode,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumAttempts, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE media_event_inbox
               SET status = CASE WHEN attempt_count >= $maximumAttempts THEN $failed ELSE $retry END,
                   next_attempt_at = $nextAttemptAt,
                   lease_expires_at = NULL,
                   completed_at = CASE WHEN attempt_count >= $maximumAttempts THEN $now ELSE NULL END,
                   outcome_code = $errorCode
             WHERE id = $id AND status = $processing
            RETURNING status;
            """;
        command.Parameters.AddWithValue("$maximumAttempts", maximumAttempts);
        command.Parameters.AddWithValue("$failed", (int)MediaEventStatus.Failed);
        command.Parameters.AddWithValue("$retry", (int)MediaEventStatus.Retry);
        command.Parameters.AddWithValue("$processing", (int)MediaEventStatus.Processing);
        command.Parameters.AddWithValue("$nextAttemptAt", FormatUtc(nextAttemptAt));
        command.Parameters.AddWithValue("$now", FormatUtc(failedAt));
        command.Parameters.AddWithValue("$errorCode", LimitCode(errorCode));
        command.Parameters.AddWithValue("$id", eventId.ToString("D"));
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return value is null or DBNull
            ? null
            : (MediaEventStatus)Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc />
    public async Task<int> PruneTerminalBeforeAsync(
        DateTimeOffset cutoff,
        CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            DELETE FROM media_event_inbox
             WHERE (status = $completed OR status = $failed)
               AND completed_at IS NOT NULL
               AND completed_at < $cutoff;
            """;
        command.Parameters.AddWithValue("$completed", (int)MediaEventStatus.Completed);
        command.Parameters.AddWithValue("$failed", (int)MediaEventStatus.Failed);
        command.Parameters.AddWithValue("$cutoff", FormatUtc(cutoff));
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static void AddIds(SqliteCommand command, string[] names, IReadOnlyList<Guid> ids)
    {
        for (var index = 0; index < ids.Count; index++)
        {
            command.Parameters.AddWithValue(names[index], ids[index].ToString("D"));
        }
    }

    private static string LimitCode(string value) => value.Length <= 128 ? value : value[..128];

    private static string FormatUtc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseUtc(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime();
}
