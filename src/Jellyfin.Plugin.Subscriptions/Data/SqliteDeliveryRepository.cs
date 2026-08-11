using System.Globalization;
using Jellyfin.Plugin.Subscriptions.Domain;
using Microsoft.Data.Sqlite;

namespace Jellyfin.Plugin.Subscriptions.Data;

/// <summary>SQLite delivery repository with database-backed idempotency and dispatch leases.</summary>
public sealed class SqliteDeliveryRepository : IDeliveryRepository
{
    private const string SelectColumns = """
        id, user_id, item_id, aggregate_key, event_type, channel_id,
        matched_subscriptions_json, status, attempt_count, created_at, sent_at,
        next_attempt_at, error_summary, lease_expires_at
        """;

    private readonly ISubscriptionDbConnectionFactory _connectionFactory;

    /// <summary>Initializes the repository.</summary>
    public SqliteDeliveryRepository(ISubscriptionDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <inheritdoc />
    public async Task<Delivery?> GetAsync(Guid deliveryId, CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {SelectColumns} FROM deliveries WHERE id = $id;";
        command.Parameters.AddWithValue("$id", deliveryId.ToString("D"));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? ReadDelivery(reader) : null;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DeliveryHistoryEntry>> ListForUserAsync(
        Guid userId,
        int limit,
        int offset,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, 100);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT d.id, c.name, c.provider, d.status, d.attempt_count,
                   d.created_at, d.sent_at, d.next_attempt_at, d.error_summary,
                   d.matched_subscriptions_json
              FROM deliveries d
              JOIN notification_channels c ON c.id = d.channel_id
             WHERE d.user_id = $userId
             ORDER BY d.created_at DESC, d.id DESC
             LIMIT $limit OFFSET $offset;
            """;
        command.Parameters.AddWithValue("$userId", userId.ToString("D"));
        command.Parameters.AddWithValue("$limit", limit);
        command.Parameters.AddWithValue("$offset", offset);
        var result = new List<DeliveryHistoryEntry>(limit);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add(new DeliveryHistoryEntry(
                Guid.Parse(reader.GetString(0)),
                reader.GetString(1),
                reader.GetString(2),
                (DeliveryStatus)reader.GetInt32(3),
                reader.GetInt32(4),
                ParseUtc(reader.GetString(5)),
                ParseNullableUtc(reader, 6),
                ParseNullableUtc(reader, 7),
                reader.IsDBNull(8) ? null : reader.GetString(8),
                reader.GetString(9)));
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<bool> TryCreateAsync(Delivery delivery, CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT OR IGNORE INTO deliveries(
                id, user_id, item_id, aggregate_key, event_type, channel_id,
                matched_subscriptions_json, status, attempt_count, created_at, sent_at,
                next_attempt_at, error_summary, lease_expires_at)
            VALUES(
                $id, $userId, $itemId, $aggregateKey, $eventType, $channelId,
                $matchedSubscriptionsJson, $status, $attemptCount, $createdAt, $sentAt,
                $nextAttemptAt, $errorSummary, $leaseExpiresAt);
            """;
        AddDeliveryParameters(command, delivery);
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Delivery>> LeaseDueAsync(
        int limit,
        DateTimeOffset now,
        TimeSpan leaseDuration,
        int maximumAttempts,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, 100);
        if (leaseDuration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(leaseDuration));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(maximumAttempts, 1);

        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = connection.BeginTransaction(deferred: false);
        var nowText = FormatUtc(now);

        await using (var recoveryCommand = connection.CreateCommand())
        {
            recoveryCommand.Transaction = transaction;
            recoveryCommand.CommandText = """
                UPDATE deliveries
                   SET status = CASE WHEN attempt_count >= $maximumAttempts THEN $failed ELSE $retry END,
                       next_attempt_at = CASE WHEN attempt_count >= $maximumAttempts THEN NULL ELSE $now END,
                       lease_expires_at = NULL,
                       error_summary = 'dispatch_lease_expired'
                 WHERE status = $sending
                   AND lease_expires_at IS NOT NULL
                   AND lease_expires_at <= $now;
                """;
            recoveryCommand.Parameters.AddWithValue("$retry", (int)DeliveryStatus.Retry);
            recoveryCommand.Parameters.AddWithValue("$failed", (int)DeliveryStatus.Failed);
            recoveryCommand.Parameters.AddWithValue("$sending", (int)DeliveryStatus.Sending);
            recoveryCommand.Parameters.AddWithValue("$maximumAttempts", maximumAttempts);
            recoveryCommand.Parameters.AddWithValue("$now", nowText);
            await recoveryCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        var deliveryIds = new List<Guid>(limit);
        await using (var selectCommand = connection.CreateCommand())
        {
            selectCommand.Transaction = transaction;
            selectCommand.CommandText = """
                SELECT id
                  FROM deliveries
                 WHERE (status = $pending OR status = $retry)
                   AND attempt_count < $maximumAttempts
                   AND (next_attempt_at IS NULL OR next_attempt_at <= $now)
                 ORDER BY created_at, id
                 LIMIT $limit;
                """;
            selectCommand.Parameters.AddWithValue("$pending", (int)DeliveryStatus.Pending);
            selectCommand.Parameters.AddWithValue("$retry", (int)DeliveryStatus.Retry);
            selectCommand.Parameters.AddWithValue("$now", nowText);
            selectCommand.Parameters.AddWithValue("$limit", limit);
            selectCommand.Parameters.AddWithValue("$maximumAttempts", maximumAttempts);
            await using var reader = await selectCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                deliveryIds.Add(Guid.Parse(reader.GetString(0)));
            }
        }

        if (deliveryIds.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return [];
        }

        var parameterNames = deliveryIds.Select((_, index) => "$id" + index).ToArray();
        await using (var leaseCommand = connection.CreateCommand())
        {
            leaseCommand.Transaction = transaction;
            leaseCommand.CommandText = $"""
                UPDATE deliveries
                   SET status = $sending,
                       attempt_count = attempt_count + 1,
                       lease_expires_at = $leaseExpiresAt,
                       error_summary = NULL
                 WHERE id IN ({string.Join(", ", parameterNames)});
                """;
            leaseCommand.Parameters.AddWithValue("$sending", (int)DeliveryStatus.Sending);
            leaseCommand.Parameters.AddWithValue("$leaseExpiresAt", FormatUtc(now + leaseDuration));
            for (var index = 0; index < deliveryIds.Count; index++)
            {
                leaseCommand.Parameters.AddWithValue(parameterNames[index], deliveryIds[index].ToString("D"));
            }

            await leaseCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        var leased = new List<Delivery>(deliveryIds.Count);
        await using (var readCommand = connection.CreateCommand())
        {
            readCommand.Transaction = transaction;
            readCommand.CommandText = $"""
                SELECT {SelectColumns}
                  FROM deliveries
                 WHERE id IN ({string.Join(", ", parameterNames)})
                 ORDER BY created_at, id;
                """;
            for (var index = 0; index < deliveryIds.Count; index++)
            {
                readCommand.Parameters.AddWithValue(parameterNames[index], deliveryIds[index].ToString("D"));
            }

            await using var reader = await readCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                leased.Add(ReadDelivery(reader));
            }
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return leased;
    }

    /// <inheritdoc />
    public async Task<bool> MarkSentAsync(
        Guid deliveryId,
        DateTimeOffset sentAt,
        CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE deliveries
               SET status = $sent,
                   sent_at = $sentAt,
                   next_attempt_at = NULL,
                   lease_expires_at = NULL,
                   error_summary = NULL
             WHERE id = $id AND status = $sending;
            """;
        command.Parameters.AddWithValue("$sent", (int)DeliveryStatus.Sent);
        command.Parameters.AddWithValue("$sending", (int)DeliveryStatus.Sending);
        command.Parameters.AddWithValue("$sentAt", FormatUtc(sentAt));
        command.Parameters.AddWithValue("$id", deliveryId.ToString("D"));
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
    }

    /// <inheritdoc />
    public async Task<DeliveryStatus?> MarkFailedAttemptAsync(
        Guid deliveryId,
        int maximumAttempts,
        DateTimeOffset nextAttemptAt,
        string errorSummary,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumAttempts, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(errorSummary);

        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE deliveries
               SET status = CASE WHEN attempt_count >= $maximumAttempts THEN $failed ELSE $retry END,
                   next_attempt_at = CASE WHEN attempt_count >= $maximumAttempts THEN NULL ELSE $nextAttemptAt END,
                   lease_expires_at = NULL,
                   error_summary = $errorSummary
             WHERE id = $id AND status = $sending
            RETURNING status;
            """;
        command.Parameters.AddWithValue("$maximumAttempts", maximumAttempts);
        command.Parameters.AddWithValue("$failed", (int)DeliveryStatus.Failed);
        command.Parameters.AddWithValue("$retry", (int)DeliveryStatus.Retry);
        command.Parameters.AddWithValue("$sending", (int)DeliveryStatus.Sending);
        command.Parameters.AddWithValue("$nextAttemptAt", FormatUtc(nextAttemptAt));
        command.Parameters.AddWithValue("$errorSummary", LimitError(errorSummary));
        command.Parameters.AddWithValue("$id", deliveryId.ToString("D"));
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return value is null || value is DBNull ? null : (DeliveryStatus)Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc />
    public async Task<bool> MarkSkippedAsync(
        Guid deliveryId,
        string reason,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE deliveries
               SET status = $skipped,
                   next_attempt_at = NULL,
                   lease_expires_at = NULL,
                   error_summary = $reason
             WHERE id = $id AND status = $sending;
            """;
        command.Parameters.AddWithValue("$skipped", (int)DeliveryStatus.Skipped);
        command.Parameters.AddWithValue("$reason", LimitError(reason));
        command.Parameters.AddWithValue("$id", deliveryId.ToString("D"));
        command.Parameters.AddWithValue("$sending", (int)DeliveryStatus.Sending);
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
    }

    /// <inheritdoc />
    public async Task<bool> RetryAsync(
        Guid userId,
        Guid deliveryId,
        DateTimeOffset retryAt,
        CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE deliveries
               SET status = $retry,
                   attempt_count = 0,
                   sent_at = NULL,
                   next_attempt_at = $retryAt,
                   error_summary = NULL,
                   lease_expires_at = NULL
             WHERE id = $id
               AND user_id = $userId
               AND (status = $failed OR status = $skipped);
            """;
        command.Parameters.AddWithValue("$retry", (int)DeliveryStatus.Retry);
        command.Parameters.AddWithValue("$failed", (int)DeliveryStatus.Failed);
        command.Parameters.AddWithValue("$skipped", (int)DeliveryStatus.Skipped);
        command.Parameters.AddWithValue("$retryAt", FormatUtc(retryAt));
        command.Parameters.AddWithValue("$id", deliveryId.ToString("D"));
        command.Parameters.AddWithValue("$userId", userId.ToString("D"));
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
    }

    private static void AddDeliveryParameters(SqliteCommand command, Delivery delivery)
    {
        command.Parameters.AddWithValue("$id", delivery.Id.ToString("D"));
        command.Parameters.AddWithValue("$userId", delivery.UserId.ToString("D"));
        command.Parameters.AddWithValue("$itemId", delivery.ItemId?.ToString("D") ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("$aggregateKey", delivery.AggregateKey);
        command.Parameters.AddWithValue("$eventType", delivery.EventType);
        command.Parameters.AddWithValue("$channelId", delivery.ChannelId.ToString("D"));
        command.Parameters.AddWithValue("$matchedSubscriptionsJson", delivery.MatchedSubscriptionsJson);
        command.Parameters.AddWithValue("$status", (int)delivery.Status);
        command.Parameters.AddWithValue("$attemptCount", delivery.AttemptCount);
        command.Parameters.AddWithValue("$createdAt", FormatUtc(delivery.CreatedAt));
        command.Parameters.AddWithValue("$sentAt", FormatNullableUtc(delivery.SentAt));
        command.Parameters.AddWithValue("$nextAttemptAt", FormatNullableUtc(delivery.NextAttemptAt));
        command.Parameters.AddWithValue("$errorSummary", (object?)delivery.ErrorSummary ?? DBNull.Value);
        command.Parameters.AddWithValue("$leaseExpiresAt", FormatNullableUtc(delivery.LeaseExpiresAt));
    }

    private static Delivery ReadDelivery(SqliteDataReader reader) => new()
    {
        Id = Guid.Parse(reader.GetString(0)),
        UserId = Guid.Parse(reader.GetString(1)),
        ItemId = reader.IsDBNull(2) ? null : Guid.Parse(reader.GetString(2)),
        AggregateKey = reader.GetString(3),
        EventType = reader.GetString(4),
        ChannelId = Guid.Parse(reader.GetString(5)),
        MatchedSubscriptionsJson = reader.GetString(6),
        Status = (DeliveryStatus)reader.GetInt32(7),
        AttemptCount = reader.GetInt32(8),
        CreatedAt = ParseUtc(reader.GetString(9)),
        SentAt = ParseNullableUtc(reader, 10),
        NextAttemptAt = ParseNullableUtc(reader, 11),
        ErrorSummary = reader.IsDBNull(12) ? null : reader.GetString(12),
        LeaseExpiresAt = ParseNullableUtc(reader, 13)
    };

    private static string LimitError(string value) => value.Length <= 512 ? value : value[..512];

    private static string FormatUtc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static object FormatNullableUtc(DateTimeOffset? value) =>
        value.HasValue ? FormatUtc(value.Value) : DBNull.Value;

    private static DateTimeOffset ParseUtc(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime();

    private static DateTimeOffset? ParseNullableUtc(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : ParseUtc(reader.GetString(ordinal));
}
