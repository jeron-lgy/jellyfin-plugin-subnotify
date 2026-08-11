using System.Globalization;
using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Events;

namespace Jellyfin.Plugin.Subscriptions.Data;

/// <summary>SQLite aggregate diagnostics implementation.</summary>
public sealed class SqliteSubscriptionDiagnosticsRepository : ISubscriptionDiagnosticsRepository
{
    private readonly ISubscriptionDbConnectionFactory _connectionFactory;
    private readonly TimeProvider _timeProvider;

    /// <summary>Initializes the repository.</summary>
    public SqliteSubscriptionDiagnosticsRepository(
        ISubscriptionDbConnectionFactory connectionFactory,
        TimeProvider timeProvider)
    {
        _connectionFactory = connectionFactory;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public async Task<SubscriptionDiagnosticsSnapshot> GetAsync(CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        var subscriptions = await CountAsync(connection, "subscriptions", null, cancellationToken).ConfigureAwait(false);
        var enabledSubscriptions = await CountAsync(connection, "subscriptions", "enabled = 1", cancellationToken).ConfigureAwait(false);
        var channels = await CountAsync(connection, "notification_channels", "deleted_at IS NULL", cancellationToken).ConfigureAwait(false);
        var enabledChannels = await CountAsync(connection, "notification_channels", "deleted_at IS NULL AND enabled = 1", cancellationToken).ConfigureAwait(false);
        var deliveries = await CountAsync(connection, "deliveries", null, cancellationToken).ConfigureAwait(false);
        var now = _timeProvider.GetUtcNow();
        var dueDeliveries = await CountDueDeliveriesAsync(connection, now, cancellationToken).ConfigureAwait(false);
        var byStatus = await CountDeliveriesByStatusAsync(connection, cancellationToken).ConfigureAwait(false);
        var events = await CountAsync(connection, "media_event_inbox", null, cancellationToken).ConfigureAwait(false);
        var dueEvents = await CountDueEventsAsync(connection, now, cancellationToken).ConfigureAwait(false);
        var eventsByStatus = await CountEventsByStatusAsync(connection, cancellationToken).ConfigureAwait(false);
        var recentEvents = await ListRecentEventsAsync(connection, 20, cancellationToken).ConfigureAwait(false);
        return new SubscriptionDiagnosticsSnapshot(
            subscriptions,
            enabledSubscriptions,
            channels,
            enabledChannels,
            deliveries,
            byStatus,
            dueDeliveries,
            events,
            eventsByStatus,
            dueEvents,
            recentEvents);
    }

    private static async Task<int> CountAsync(
        Microsoft.Data.Sqlite.SqliteConnection connection,
        string table,
        string? predicate,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {table}{(predicate is null ? string.Empty : " WHERE " + predicate)};";
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }

    private static async Task<int> CountDueDeliveriesAsync(
        Microsoft.Data.Sqlite.SqliteConnection connection,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*)
              FROM deliveries
             WHERE (status = $pending OR status = $retry)
               AND (next_attempt_at IS NULL OR next_attempt_at <= $now);
            """;
        command.Parameters.AddWithValue("$pending", (int)DeliveryStatus.Pending);
        command.Parameters.AddWithValue("$retry", (int)DeliveryStatus.Retry);
        command.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }

    private static async Task<IReadOnlyDictionary<DeliveryStatus, int>> CountDeliveriesByStatusAsync(
        Microsoft.Data.Sqlite.SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        var result = Enum.GetValues<DeliveryStatus>().ToDictionary(status => status, _ => 0);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT status, COUNT(*) FROM deliveries GROUP BY status;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result[(DeliveryStatus)reader.GetInt32(0)] = reader.GetInt32(1);
        }

        return result;
    }

    private static async Task<int> CountDueEventsAsync(
        Microsoft.Data.Sqlite.SqliteConnection connection,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*)
              FROM media_event_inbox
             WHERE (status = $pending OR status = $retry)
               AND next_attempt_at <= $now;
            """;
        command.Parameters.AddWithValue("$pending", (int)MediaEventStatus.Pending);
        command.Parameters.AddWithValue("$retry", (int)MediaEventStatus.Retry);
        command.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }

    private static async Task<IReadOnlyDictionary<MediaEventStatus, int>> CountEventsByStatusAsync(
        Microsoft.Data.Sqlite.SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        var result = Enum.GetValues<MediaEventStatus>().ToDictionary(status => status, _ => 0);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT status, COUNT(*) FROM media_event_inbox GROUP BY status;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result[(MediaEventStatus)reader.GetInt32(0)] = reader.GetInt32(1);
        }

        return result;
    }

    private static async Task<IReadOnlyList<MediaEventDiagnosticEntry>> ListRecentEventsAsync(
        Microsoft.Data.Sqlite.SqliteConnection connection,
        int limit,
        CancellationToken cancellationToken)
    {
        var result = new List<MediaEventDiagnosticEntry>(limit);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT media_kind, status, attempt_count, collected_at, next_attempt_at,
                   completed_at, outcome_code
              FROM media_event_inbox
             ORDER BY collected_at DESC, id DESC
             LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$limit", limit);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add(new MediaEventDiagnosticEntry(
                (SupportedMediaKind)reader.GetInt32(0),
                (MediaEventStatus)reader.GetInt32(1),
                reader.GetInt32(2),
                ParseUtc(reader.GetString(3)),
                ParseUtc(reader.GetString(4)),
                reader.IsDBNull(5) ? null : ParseUtc(reader.GetString(5)),
                reader.IsDBNull(6) ? null : reader.GetString(6)));
        }

        return result;
    }

    private static DateTimeOffset ParseUtc(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime();
}
