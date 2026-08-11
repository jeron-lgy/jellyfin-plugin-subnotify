using System.Globalization;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Data;

/// <summary>SQLite implementation of the user-scoped subscription repository.</summary>
public sealed class SqliteSubscriptionRepository : ISubscriptionRepository
{
    private const string SelectColumns = """
        id, user_id, target_type, target_id, target_name, normalized_name,
        provider_ids_json, scope_type, scope_library_id, enabled, created_at, updated_at
        """;

    private readonly ISubscriptionDbConnectionFactory _connectionFactory;

    /// <summary>Initializes the repository.</summary>
    public SqliteSubscriptionRepository(ISubscriptionDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Subscription>> ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT {SelectColumns}
              FROM subscriptions
             WHERE user_id = $userId
             ORDER BY created_at DESC;
            """;
        command.Parameters.AddWithValue("$userId", userId.ToString("D"));

        var result = new List<Subscription>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add(ReadSubscription(reader));
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Subscription>> ListEnabledAsync(CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT {SelectColumns}
              FROM subscriptions
             WHERE enabled = 1
             ORDER BY user_id, id;
            """;

        var result = new List<Subscription>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add(ReadSubscription(reader));
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Subscription>> ListCandidatesAsync(
        ResolvedMedia media,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(media);
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        var clauses = new List<string>
        {
            "(target_type = $libraryTarget AND target_id = $libraryId COLLATE NOCASE)"
        };
        command.Parameters.AddWithValue("$libraryTarget", (int)SubscriptionTargetType.Library);
        command.Parameters.AddWithValue("$libraryId", media.LibraryId.ToString("D"));

        AddTargetClause(
            command,
            clauses,
            "actor",
            SubscriptionTargetType.Actor,
            media.PersonIds);
        AddNormalizedNameClause(
            command,
            clauses,
            "actorName",
            SubscriptionTargetType.Actor,
            media.ActorNames);
        AddTargetClause(
            command,
            clauses,
            "tag",
            SubscriptionTargetType.Tag,
            media.Tags);
        command.CommandText = $"""
            SELECT {SelectColumns}
              FROM subscriptions
             WHERE enabled = 1
               AND (scope_type = $allScope
                    OR (scope_type = $libraryScope AND scope_library_id = $libraryId))
               AND ({string.Join(" OR ", clauses)})
             ORDER BY user_id, id;
            """;
        command.Parameters.AddWithValue("$allScope", (int)SubscriptionScopeType.AllAuthorizedLibraries);
        command.Parameters.AddWithValue("$libraryScope", (int)SubscriptionScopeType.Library);

        var result = new List<Subscription>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add(ReadSubscription(reader));
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Subscription>> ListByIdsAsync(
        Guid userId,
        IReadOnlyCollection<Guid> subscriptionIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(subscriptionIds);
        var ids = subscriptionIds.Distinct().ToArray();
        if (ids.Length == 0)
        {
            return [];
        }

        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        var parameterNames = ids.Select((_, index) => "$id" + index).ToArray();
        command.CommandText = $"""
            SELECT {SelectColumns}
              FROM subscriptions
             WHERE user_id = $userId
               AND id IN ({string.Join(", ", parameterNames)})
             ORDER BY id;
            """;
        command.Parameters.AddWithValue("$userId", userId.ToString("D"));
        AddGuidParameters(command, parameterNames, ids);
        var result = new List<Subscription>(ids.Length);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add(ReadSubscription(reader));
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<Subscription?> GetAsync(
        Guid userId,
        Guid subscriptionId,
        CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT {SelectColumns}
              FROM subscriptions
             WHERE id = $id AND user_id = $userId;
            """;
        command.Parameters.AddWithValue("$id", subscriptionId.ToString("D"));
        command.Parameters.AddWithValue("$userId", userId.ToString("D"));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? ReadSubscription(reader) : null;
    }

    /// <inheritdoc />
    public async Task<int> CountAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM subscriptions WHERE user_id = $userId;";
        command.Parameters.AddWithValue("$userId", userId.ToString("D"));
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc />
    public async Task<Subscription> CreateAsync(Subscription subscription, CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO subscriptions(
                id, user_id, target_type, target_id, target_name, normalized_name, provider_ids_json,
                scope_type, scope_library_id, enabled, created_at, updated_at)
            VALUES(
                $id, $userId, $targetType, $targetId, $targetName, $normalizedName, $providerIdsJson,
                $scopeType, $scopeLibraryId, $enabled, $createdAt, $updatedAt);
            """;
        command.Parameters.AddWithValue("$id", subscription.Id.ToString("D"));
        command.Parameters.AddWithValue("$userId", subscription.UserId.ToString("D"));
        command.Parameters.AddWithValue("$targetType", (int)subscription.TargetType);
        command.Parameters.AddWithValue("$targetId", subscription.TargetId);
        command.Parameters.AddWithValue("$targetName", subscription.TargetName);
        command.Parameters.AddWithValue("$normalizedName", (object?)subscription.NormalizedName ?? DBNull.Value);
        command.Parameters.AddWithValue("$providerIdsJson", (object?)subscription.ProviderIdsJson ?? DBNull.Value);
        command.Parameters.AddWithValue("$scopeType", (int)subscription.ScopeType);
        command.Parameters.AddWithValue("$scopeLibraryId", subscription.ScopeLibraryId?.ToString("D") ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("$enabled", subscription.Enabled ? 1 : 0);
        command.Parameters.AddWithValue("$createdAt", subscription.CreatedAt.ToString("O"));
        command.Parameters.AddWithValue("$updatedAt", subscription.UpdatedAt.ToString("O"));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        return subscription;
    }

    /// <inheritdoc />
    public async Task<bool> UpdateAsync(
        Guid userId,
        Subscription subscription,
        CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE subscriptions
               SET scope_type = $scopeType,
                   scope_library_id = $scopeLibraryId,
                   enabled = $enabled,
                   updated_at = $updatedAt
             WHERE id = $id AND user_id = $userId;
            """;
        command.Parameters.AddWithValue("$scopeType", (int)subscription.ScopeType);
        command.Parameters.AddWithValue("$scopeLibraryId", subscription.ScopeLibraryId?.ToString("D") ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("$enabled", subscription.Enabled ? 1 : 0);
        command.Parameters.AddWithValue("$updatedAt", subscription.UpdatedAt.ToString("O"));
        command.Parameters.AddWithValue("$id", subscription.Id.ToString("D"));
        command.Parameters.AddWithValue("$userId", userId.ToString("D"));
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
    }

    /// <inheritdoc />
    public async Task<bool> DeleteAsync(Guid userId, Guid subscriptionId, CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM subscriptions WHERE id = $id AND user_id = $userId;";
        command.Parameters.AddWithValue("$id", subscriptionId.ToString("D"));
        command.Parameters.AddWithValue("$userId", userId.ToString("D"));
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> GetChannelOverridesAsync(
        Guid userId,
        Guid subscriptionId,
        CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT sc.channel_id
              FROM subscription_channels sc
              JOIN subscriptions s ON s.id = sc.subscription_id
              JOIN notification_channels c ON c.id = sc.channel_id
             WHERE s.id = $subscriptionId
               AND s.user_id = $userId
               AND c.user_id = $userId
               AND c.deleted_at IS NULL
             ORDER BY sc.channel_id;
            """;
        command.Parameters.AddWithValue("$subscriptionId", subscriptionId.ToString("D"));
        command.Parameters.AddWithValue("$userId", userId.ToString("D"));
        var result = new List<Guid>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add(Guid.Parse(reader.GetString(0)));
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<Guid>>> GetChannelOverridesBySubscriptionIdsAsync(
        Guid userId,
        IReadOnlyCollection<Guid> subscriptionIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(subscriptionIds);
        var ids = subscriptionIds.Distinct().ToArray();
        if (ids.Length == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<Guid>>();
        }

        var values = ids.ToDictionary(id => id, _ => new List<Guid>());
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        var parameterNames = ids.Select((_, index) => "$id" + index).ToArray();
        command.CommandText = $"""
            SELECT sc.subscription_id, sc.channel_id
              FROM subscription_channels sc
              JOIN subscriptions s ON s.id = sc.subscription_id
              JOIN notification_channels c ON c.id = sc.channel_id
             WHERE s.user_id = $userId
               AND c.user_id = $userId
               AND c.deleted_at IS NULL
               AND sc.subscription_id IN ({string.Join(", ", parameterNames)})
             ORDER BY sc.subscription_id, sc.channel_id;
            """;
        command.Parameters.AddWithValue("$userId", userId.ToString("D"));
        AddGuidParameters(command, parameterNames, ids);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var subscriptionId = Guid.Parse(reader.GetString(0));
            if (values.TryGetValue(subscriptionId, out var channelIds))
            {
                channelIds.Add(Guid.Parse(reader.GetString(1)));
            }
        }

        return values.ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlyList<Guid>)pair.Value);
    }

    /// <inheritdoc />
    public async Task<bool> SetChannelOverridesAsync(
        Guid userId,
        Guid subscriptionId,
        IReadOnlyCollection<Guid> channelIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(channelIds);
        var distinctChannelIds = channelIds.Distinct().ToArray();
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = connection.BeginTransaction(deferred: false);

        if (!await IsSubscriptionOwnedAsync(
                connection,
                transaction,
                userId,
                subscriptionId,
                cancellationToken).ConfigureAwait(false))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return false;
        }

        if (distinctChannelIds.Length > 0
            && !await AreChannelsOwnedAsync(
                connection,
                transaction,
                userId,
                distinctChannelIds,
                cancellationToken).ConfigureAwait(false))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return false;
        }

        await using (var deleteCommand = connection.CreateCommand())
        {
            deleteCommand.Transaction = transaction;
            deleteCommand.CommandText = "DELETE FROM subscription_channels WHERE subscription_id = $subscriptionId;";
            deleteCommand.Parameters.AddWithValue("$subscriptionId", subscriptionId.ToString("D"));
            await deleteCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        foreach (var channelId in distinctChannelIds)
        {
            await using var insertCommand = connection.CreateCommand();
            insertCommand.Transaction = transaction;
            insertCommand.CommandText = """
                INSERT INTO subscription_channels(subscription_id, channel_id)
                VALUES ($subscriptionId, $channelId);
                """;
            insertCommand.Parameters.AddWithValue("$subscriptionId", subscriptionId.ToString("D"));
            insertCommand.Parameters.AddWithValue("$channelId", channelId.ToString("D"));
            await insertCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc />
    public async Task<int?> AddChannelToAllAsync(
        Guid userId,
        Guid channelId,
        CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = connection.BeginTransaction(deferred: false);

        if (!await AreChannelsOwnedAsync(
                connection,
                transaction,
                userId,
                [channelId],
                cancellationToken).ConfigureAwait(false))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }

        var defaultRouteSubscriptionIds = new List<Guid>();
        await using (var subscriptionCommand = connection.CreateCommand())
        {
            subscriptionCommand.Transaction = transaction;
            subscriptionCommand.CommandText = """
                SELECT s.id
                  FROM subscriptions s
                 WHERE s.user_id = $userId
                   AND NOT EXISTS (
                       SELECT 1
                         FROM subscription_channels sc
                        WHERE sc.subscription_id = s.id)
                 ORDER BY s.id;
                """;
            subscriptionCommand.Parameters.AddWithValue("$userId", userId.ToString("D"));
            await using var reader = await subscriptionCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                defaultRouteSubscriptionIds.Add(Guid.Parse(reader.GetString(0)));
            }
        }

        var defaultChannelIds = new List<Guid>();
        await using (var defaultCommand = connection.CreateCommand())
        {
            defaultCommand.Transaction = transaction;
            defaultCommand.CommandText = """
                SELECT id
                  FROM notification_channels
                 WHERE user_id = $userId
                   AND deleted_at IS NULL
                   AND enabled = 1
                   AND is_default = 1
                 ORDER BY id;
                """;
            defaultCommand.Parameters.AddWithValue("$userId", userId.ToString("D"));
            await using var reader = await defaultCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                defaultChannelIds.Add(Guid.Parse(reader.GetString(0)));
            }
        }

        foreach (var subscriptionId in defaultRouteSubscriptionIds)
        {
            foreach (var defaultChannelId in defaultChannelIds)
            {
                await InsertChannelOverrideAsync(
                    connection,
                    transaction,
                    subscriptionId,
                    defaultChannelId,
                    cancellationToken).ConfigureAwait(false);
            }
        }

        int affectedSubscriptions;
        await using (var countCommand = connection.CreateCommand())
        {
            countCommand.Transaction = transaction;
            countCommand.CommandText = """
                SELECT COUNT(*)
                  FROM subscriptions s
                 WHERE s.user_id = $userId
                   AND NOT EXISTS (
                       SELECT 1
                         FROM subscription_channels sc
                        WHERE sc.subscription_id = s.id
                          AND sc.channel_id = $channelId);
                """;
            countCommand.Parameters.AddWithValue("$userId", userId.ToString("D"));
            countCommand.Parameters.AddWithValue("$channelId", channelId.ToString("D"));
            var count = await countCommand.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            affectedSubscriptions = Convert.ToInt32(count, CultureInfo.InvariantCulture);
        }

        await using (var insertCommand = connection.CreateCommand())
        {
            insertCommand.Transaction = transaction;
            insertCommand.CommandText = """
                INSERT OR IGNORE INTO subscription_channels(subscription_id, channel_id)
                SELECT id, $channelId
                  FROM subscriptions
                 WHERE user_id = $userId;
                """;
            insertCommand.Parameters.AddWithValue("$userId", userId.ToString("D"));
            insertCommand.Parameters.AddWithValue("$channelId", channelId.ToString("D"));
            await insertCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return affectedSubscriptions;
    }

    private static async Task InsertChannelOverrideAsync(
        Microsoft.Data.Sqlite.SqliteConnection connection,
        Microsoft.Data.Sqlite.SqliteTransaction transaction,
        Guid subscriptionId,
        Guid channelId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT OR IGNORE INTO subscription_channels(subscription_id, channel_id)
            VALUES ($subscriptionId, $channelId);
            """;
        command.Parameters.AddWithValue("$subscriptionId", subscriptionId.ToString("D"));
        command.Parameters.AddWithValue("$channelId", channelId.ToString("D"));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<bool> IsSubscriptionOwnedAsync(
        Microsoft.Data.Sqlite.SqliteConnection connection,
        Microsoft.Data.Sqlite.SqliteTransaction transaction,
        Guid userId,
        Guid subscriptionId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT COUNT(*) FROM subscriptions WHERE id = $id AND user_id = $userId;";
        command.Parameters.AddWithValue("$id", subscriptionId.ToString("D"));
        command.Parameters.AddWithValue("$userId", userId.ToString("D"));
        var count = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(count, CultureInfo.InvariantCulture) == 1;
    }

    private static void AddTargetClause(
        Microsoft.Data.Sqlite.SqliteCommand command,
        ICollection<string> clauses,
        string prefix,
        SubscriptionTargetType targetType,
        IEnumerable<string> targetIds)
    {
        var values = targetIds.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (values.Length == 0)
        {
            return;
        }

        var typeParameter = "$" + prefix + "Target";
        var valueParameters = values.Select((_, index) => "$" + prefix + index).ToArray();
        clauses.Add($"(target_type = {typeParameter} AND target_id COLLATE NOCASE IN ({string.Join(", ", valueParameters)}))");
        command.Parameters.AddWithValue(typeParameter, (int)targetType);
        for (var index = 0; index < values.Length; index++)
        {
            command.Parameters.AddWithValue(valueParameters[index], values[index]);
        }
    }

    private static void AddNormalizedNameClause(
        Microsoft.Data.Sqlite.SqliteCommand command,
        ICollection<string> clauses,
        string prefix,
        SubscriptionTargetType targetType,
        IEnumerable<string> names)
    {
        var values = names
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim().ToUpperInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (values.Length == 0)
        {
            return;
        }

        var typeParameter = "$" + prefix + "Target";
        var valueParameters = values.Select((_, index) => "$" + prefix + index).ToArray();
        clauses.Add($"(target_type = {typeParameter} AND normalized_name COLLATE NOCASE IN ({string.Join(", ", valueParameters)}))");
        command.Parameters.AddWithValue(typeParameter, (int)targetType);
        for (var index = 0; index < values.Length; index++)
        {
            command.Parameters.AddWithValue(valueParameters[index], values[index]);
        }
    }

    private static void AddGuidParameters(
        Microsoft.Data.Sqlite.SqliteCommand command,
        IReadOnlyList<string> parameterNames,
        IReadOnlyList<Guid> ids)
    {
        for (var index = 0; index < ids.Count; index++)
        {
            command.Parameters.AddWithValue(parameterNames[index], ids[index].ToString("D"));
        }
    }

    private static async Task<bool> AreChannelsOwnedAsync(
        Microsoft.Data.Sqlite.SqliteConnection connection,
        Microsoft.Data.Sqlite.SqliteTransaction transaction,
        Guid userId,
        IReadOnlyList<Guid> channelIds,
        CancellationToken cancellationToken)
    {
        var parameterNames = channelIds.Select((_, index) => "$channelId" + index).ToArray();
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"""
            SELECT COUNT(*)
              FROM notification_channels
             WHERE user_id = $userId
               AND deleted_at IS NULL
               AND id IN ({string.Join(", ", parameterNames)});
            """;
        command.Parameters.AddWithValue("$userId", userId.ToString("D"));
        for (var index = 0; index < channelIds.Count; index++)
        {
            command.Parameters.AddWithValue(parameterNames[index], channelIds[index].ToString("D"));
        }

        var count = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(count, CultureInfo.InvariantCulture) == channelIds.Count;
    }

    private static Subscription ReadSubscription(Microsoft.Data.Sqlite.SqliteDataReader reader)
    {
        var scopeLibrary = reader.IsDBNull(8) ? (Guid?)null : Guid.Parse(reader.GetString(8));
        return new Subscription
        {
            Id = Guid.Parse(reader.GetString(0)),
            UserId = Guid.Parse(reader.GetString(1)),
            TargetType = (SubscriptionTargetType)reader.GetInt32(2),
            TargetId = reader.GetString(3),
            TargetName = reader.GetString(4),
            NormalizedName = reader.IsDBNull(5) ? null : reader.GetString(5),
            ProviderIdsJson = reader.IsDBNull(6) ? null : reader.GetString(6),
            ScopeType = (SubscriptionScopeType)reader.GetInt32(7),
            ScopeLibraryId = scopeLibrary,
            Enabled = reader.GetInt32(9) == 1,
            CreatedAt = DateTimeOffset.Parse(reader.GetString(10), CultureInfo.InvariantCulture),
            UpdatedAt = DateTimeOffset.Parse(reader.GetString(11), CultureInfo.InvariantCulture)
        };
    }
}
