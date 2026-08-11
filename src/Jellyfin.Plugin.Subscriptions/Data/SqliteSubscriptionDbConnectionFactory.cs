using MediaBrowser.Common.Configuration;
using Microsoft.Data.Sqlite;

namespace Jellyfin.Plugin.Subscriptions.Data;

/// <summary>Creates SQLite connections under Jellyfin's data path.</summary>
public sealed class SqliteSubscriptionDbConnectionFactory : ISubscriptionDbConnectionFactory
{
    private readonly string _connectionString;

    /// <summary>Initializes a connection factory.</summary>
    public SqliteSubscriptionDbConnectionFactory(IApplicationPaths applicationPaths)
    {
        ArgumentNullException.ThrowIfNull(applicationPaths);
        var directory = Path.Combine(applicationPaths.DataPath, "jellyfin-subscriptions");
        Directory.CreateDirectory(directory);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(directory, "subscriptions.db"),
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            ForeignKeys = true
        }.ToString();
    }

    /// <inheritdoc />
    public SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    /// <inheritdoc />
    public async ValueTask<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        return connection;
    }
}
