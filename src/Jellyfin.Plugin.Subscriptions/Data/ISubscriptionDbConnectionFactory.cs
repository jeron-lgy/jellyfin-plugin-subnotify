using Microsoft.Data.Sqlite;

namespace Jellyfin.Plugin.Subscriptions.Data;

/// <summary>Creates opened connections to the plugin-owned database.</summary>
public interface ISubscriptionDbConnectionFactory
{
    /// <summary>Opens a configured SQLite connection synchronously for short event-capture writes.</summary>
    SqliteConnection Open();

    /// <summary>Opens a configured SQLite connection.</summary>
    ValueTask<SqliteConnection> OpenAsync(CancellationToken cancellationToken);
}
