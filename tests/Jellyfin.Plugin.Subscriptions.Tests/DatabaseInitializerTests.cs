using Microsoft.Data.Sqlite;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class DatabaseInitializerTests
{
    [Fact]
    public async Task Initialize_AppliesAllMigrationsAndCanRunAgain()
    {
        await using var database = new SqliteTestDatabase();

        await database.InitializeAsync();
        await database.InitializeAsync();

        await using var connection = await database.OpenAsync(CancellationToken.None);
        await using var versionCommand = connection.CreateCommand();
        versionCommand.CommandText = "SELECT GROUP_CONCAT(version, ',') FROM schema_migrations ORDER BY version;";
        Assert.Equal("1,2,3,4,5,6,7,8", Assert.IsType<string>(await versionCommand.ExecuteScalarAsync()));

        await using var columnCommand = connection.CreateCommand();
        columnCommand.CommandText = "SELECT COUNT(*) FROM pragma_table_info('deliveries') WHERE name = 'lease_expires_at';";
        Assert.Equal(1L, Assert.IsType<long>(await columnCommand.ExecuteScalarAsync()));

        await using var deletedColumnCommand = connection.CreateCommand();
        deletedColumnCommand.CommandText = "SELECT COUNT(*) FROM pragma_table_info('notification_channels') WHERE name = 'deleted_at';";
        Assert.Equal(1L, Assert.IsType<long>(await deletedColumnCommand.ExecuteScalarAsync()));

        await using var healthColumnsCommand = connection.CreateCommand();
        healthColumnsCommand.CommandText = """
            SELECT COUNT(*)
              FROM pragma_table_info('notification_channels')
             WHERE name IN ('last_test_at', 'last_success_at', 'last_failure_at', 'last_error_code');
            """;
        Assert.Equal(4L, Assert.IsType<long>(await healthColumnsCommand.ExecuteScalarAsync()));

        await using var sourceNameColumnCommand = connection.CreateCommand();
        sourceNameColumnCommand.CommandText = "SELECT dflt_value FROM pragma_table_info('notification_channels') WHERE name = 'notification_source_name';";
        Assert.Equal("'Jellyfin'", Assert.IsType<string>(await sourceNameColumnCommand.ExecuteScalarAsync()));

        await using var inboxTableCommand = connection.CreateCommand();
        inboxTableCommand.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'media_event_inbox';";
        Assert.Equal(1L, Assert.IsType<long>(await inboxTableCommand.ExecuteScalarAsync()));

        await using var matchIndexCommand = connection.CreateCommand();
        matchIndexCommand.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name = 'ix_subscriptions_match';";
        Assert.Equal(1L, Assert.IsType<long>(await matchIndexCommand.ExecuteScalarAsync()));

        await using var integrationTableCommand = connection.CreateCommand();
        integrationTableCommand.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'provider_integrations';";
        Assert.Equal(1L, Assert.IsType<long>(await integrationTableCommand.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task Initialize_RejectsDatabaseFromNewerPluginVersion()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        await using (var connection = await database.OpenAsync(CancellationToken.None))
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "INSERT INTO schema_migrations(version, applied_at) VALUES (999, '2026-08-08T00:00:00Z');";
            await command.ExecuteNonQueryAsync();
        }

        var initializer = new Jellyfin.Plugin.Subscriptions.Data.DatabaseInitializer(
            database,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<Jellyfin.Plugin.Subscriptions.Data.DatabaseInitializer>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() => initializer.StartAsync(CancellationToken.None));
    }
}
