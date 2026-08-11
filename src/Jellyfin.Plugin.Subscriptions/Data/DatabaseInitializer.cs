using System.Globalization;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Subscriptions.Data;

/// <summary>Applies ordered, forward-only migrations to the plugin-owned SQLite database.</summary>
public sealed class DatabaseInitializer : IHostedService
{
    private static readonly IReadOnlyList<DatabaseMigration> Migrations =
    [
        new(1, SchemaVersionOneSql),
        new(2, SchemaVersionTwoSql),
        new(3, SchemaVersionThreeSql),
        new(4, SchemaVersionFourSql),
        new(5, SchemaVersionFiveSql),
        new(6, SchemaVersionSixSql),
        new(7, SchemaVersionSevenSql),
        new(8, SchemaVersionEightSql)
    ];

    private readonly ISubscriptionDbConnectionFactory _connectionFactory;
    private readonly ILogger<DatabaseInitializer> _logger;

    /// <summary>Initializes the database service.</summary>
    public DatabaseInitializer(
        ISubscriptionDbConnectionFactory connectionFactory,
        ILogger<DatabaseInitializer> logger)
    {
        _connectionFactory = connectionFactory;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using (var bootstrapCommand = connection.CreateCommand())
        {
            bootstrapCommand.CommandText = BootstrapSql;
            await bootstrapCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        var appliedVersions = new HashSet<int>();
        await using (var versionQuery = connection.CreateCommand())
        {
            versionQuery.CommandText = "SELECT version FROM schema_migrations ORDER BY version;";
            await using var reader = await versionQuery.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                appliedVersions.Add(reader.GetInt32(0));
            }
        }

        var latestSupportedVersion = Migrations[^1].Version;
        if (appliedVersions.Any(version => version > latestSupportedVersion))
        {
            throw new InvalidOperationException("The Jellyfin SubNotify database was created by a newer plugin version.");
        }

        foreach (var migration in Migrations.Where(migration => !appliedVersions.Contains(migration.Version)))
        {
            await using var transaction = connection.BeginTransaction(deferred: false);
            await using var migrationCommand = connection.CreateCommand();
            migrationCommand.Transaction = transaction;
            migrationCommand.CommandText = migration.Sql;
            await migrationCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

            await using var recordCommand = connection.CreateCommand();
            recordCommand.Transaction = transaction;
            recordCommand.CommandText = "INSERT INTO schema_migrations(version, applied_at) VALUES ($version, $appliedAt);";
            recordCommand.Parameters.AddWithValue("$version", migration.Version);
            recordCommand.Parameters.AddWithValue(
                "$appliedAt",
                DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            await recordCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("Applied Jellyfin SubNotify database migration {SchemaVersion}", migration.Version);
        }

        _logger.LogInformation(
            "Jellyfin SubNotify database schema {SchemaVersion} is ready",
            latestSupportedVersion);
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private sealed record DatabaseMigration(int Version, string Sql);

    private const string BootstrapSql = """
        PRAGMA foreign_keys = ON;
        PRAGMA journal_mode = WAL;
        PRAGMA busy_timeout = 5000;

        CREATE TABLE IF NOT EXISTS schema_migrations (
            version INTEGER PRIMARY KEY,
            applied_at TEXT NOT NULL
        );
        """;

    private const string SchemaVersionOneSql = """
        CREATE TABLE IF NOT EXISTS subscriptions (
            id TEXT PRIMARY KEY,
            user_id TEXT NOT NULL,
            target_type INTEGER NOT NULL,
            target_id TEXT NOT NULL,
            target_name TEXT NOT NULL,
            normalized_name TEXT NULL,
            provider_ids_json TEXT NULL,
            scope_type INTEGER NOT NULL,
            scope_library_id TEXT NULL,
            enabled INTEGER NOT NULL DEFAULT 1,
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL,
            CHECK ((scope_type = 0 AND scope_library_id IS NOT NULL) OR (scope_type = 1 AND scope_library_id IS NULL))
        );

        CREATE UNIQUE INDEX IF NOT EXISTS ux_subscriptions_identity
            ON subscriptions(user_id, target_type, target_id, scope_type, IFNULL(scope_library_id, ''));
        CREATE INDEX IF NOT EXISTS ix_subscriptions_user_enabled
            ON subscriptions(user_id, enabled);

        CREATE TABLE IF NOT EXISTS notification_channels (
            id TEXT PRIMARY KEY,
            user_id TEXT NOT NULL,
            name TEXT NOT NULL,
            provider TEXT NOT NULL,
            protected_config TEXT NOT NULL,
            config_hint TEXT NULL,
            privacy_level INTEGER NOT NULL,
            enabled INTEGER NOT NULL DEFAULT 1,
            is_default INTEGER NOT NULL DEFAULT 0,
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_channels_user_enabled
            ON notification_channels(user_id, enabled);

        CREATE TABLE IF NOT EXISTS subscription_channels (
            subscription_id TEXT NOT NULL REFERENCES subscriptions(id) ON DELETE CASCADE,
            channel_id TEXT NOT NULL REFERENCES notification_channels(id) ON DELETE CASCADE,
            PRIMARY KEY(subscription_id, channel_id)
        );

        CREATE TABLE IF NOT EXISTS deliveries (
            id TEXT PRIMARY KEY,
            user_id TEXT NOT NULL,
            item_id TEXT NULL,
            aggregate_key TEXT NOT NULL,
            event_type TEXT NOT NULL,
            channel_id TEXT NOT NULL REFERENCES notification_channels(id) ON DELETE RESTRICT,
            matched_subscriptions_json TEXT NOT NULL,
            status INTEGER NOT NULL,
            attempt_count INTEGER NOT NULL DEFAULT 0,
            created_at TEXT NOT NULL,
            sent_at TEXT NULL,
            next_attempt_at TEXT NULL,
            error_summary TEXT NULL
        );
        CREATE UNIQUE INDEX IF NOT EXISTS ux_deliveries_idempotency
            ON deliveries(user_id, aggregate_key, channel_id, event_type);
        CREATE INDEX IF NOT EXISTS ix_deliveries_dispatch
            ON deliveries(status, next_attempt_at, created_at);
        """;

    private const string SchemaVersionTwoSql = """
        ALTER TABLE deliveries ADD COLUMN lease_expires_at TEXT NULL;
        CREATE INDEX IF NOT EXISTS ix_deliveries_expired_lease
            ON deliveries(status, lease_expires_at);
        """;

    private const string SchemaVersionThreeSql = """
        ALTER TABLE notification_channels ADD COLUMN deleted_at TEXT NULL;
        CREATE INDEX IF NOT EXISTS ix_channels_user_deleted
            ON notification_channels(user_id, deleted_at);
        """;

    private const string SchemaVersionFourSql = """
        ALTER TABLE notification_channels ADD COLUMN last_test_at TEXT NULL;
        ALTER TABLE notification_channels ADD COLUMN last_success_at TEXT NULL;
        ALTER TABLE notification_channels ADD COLUMN last_failure_at TEXT NULL;
        ALTER TABLE notification_channels ADD COLUMN last_error_code TEXT NULL;
        """;

    private const string SchemaVersionFiveSql = """
        CREATE TABLE media_event_inbox (
            id TEXT PRIMARY KEY,
            item_id TEXT NOT NULL,
            media_kind INTEGER NOT NULL,
            status INTEGER NOT NULL,
            attempt_count INTEGER NOT NULL DEFAULT 0,
            collected_at TEXT NOT NULL,
            next_attempt_at TEXT NOT NULL,
            lease_expires_at TEXT NULL,
            completed_at TEXT NULL,
            outcome_code TEXT NULL
        );
        CREATE UNIQUE INDEX ux_media_event_inbox_active
            ON media_event_inbox(item_id, media_kind)
            WHERE status IN (0, 1, 2);
        CREATE INDEX ix_media_event_inbox_dispatch
            ON media_event_inbox(status, next_attempt_at, collected_at);
        CREATE INDEX ix_media_event_inbox_recent
            ON media_event_inbox(collected_at DESC);
        """;

    private const string SchemaVersionSixSql = """
        CREATE INDEX ix_subscriptions_match
            ON subscriptions(enabled, target_type, target_id, scope_type, scope_library_id);
        """;

    private const string SchemaVersionSevenSql = """
        CREATE TABLE provider_integrations (
            provider TEXT PRIMARY KEY,
            protected_config TEXT NOT NULL,
            config_hint TEXT NULL,
            enabled INTEGER NOT NULL DEFAULT 1,
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL
        );
        """;

    private const string SchemaVersionEightSql = """
        ALTER TABLE notification_channels
            ADD COLUMN notification_source_name TEXT NOT NULL DEFAULT 'Jellyfin';
        """;
}
