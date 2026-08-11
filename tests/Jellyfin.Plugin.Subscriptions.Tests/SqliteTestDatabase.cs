using Jellyfin.Plugin.Subscriptions.Data;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jellyfin.Plugin.Subscriptions.Tests;

internal sealed class SqliteTestDatabase : ISubscriptionDbConnectionFactory, IAsyncDisposable
{
    private readonly SqliteConnection _anchorConnection;
    private readonly string _connectionString;

    internal SqliteTestDatabase()
    {
        var databaseName = "subscriptions-tests-" + Guid.NewGuid().ToString("N");
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databaseName,
            Mode = SqliteOpenMode.Memory,
            Cache = SqliteCacheMode.Shared,
            ForeignKeys = true
        }.ToString();
        _anchorConnection = new SqliteConnection(_connectionString);
        _anchorConnection.Open();
    }

    internal async Task InitializeAsync()
    {
        var initializer = new DatabaseInitializer(this, NullLogger<DatabaseInitializer>.Instance);
        await initializer.StartAsync(CancellationToken.None);
    }

    public SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    public async ValueTask<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    public ValueTask DisposeAsync() => _anchorConnection.DisposeAsync();
}
