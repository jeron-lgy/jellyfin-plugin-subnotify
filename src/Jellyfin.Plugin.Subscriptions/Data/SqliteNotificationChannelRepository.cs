using System.Globalization;
using Jellyfin.Plugin.Subscriptions.Domain;
using Microsoft.Data.Sqlite;

namespace Jellyfin.Plugin.Subscriptions.Data;

/// <summary>SQLite implementation of user-scoped notification channel persistence.</summary>
public sealed class SqliteNotificationChannelRepository : INotificationChannelRepository
{
    private const string SelectColumns = """
        id, user_id, name, notification_source_name, provider, protected_config, config_hint, privacy_level,
        enabled, is_default, created_at, updated_at, last_test_at, last_success_at,
        last_failure_at, last_error_code
        """;

    private readonly ISubscriptionDbConnectionFactory _connectionFactory;

    /// <summary>Initializes the repository.</summary>
    public SqliteNotificationChannelRepository(ISubscriptionDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<NotificationChannel>> ListAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT {SelectColumns}
             FROM notification_channels
             WHERE user_id = $userId
               AND deleted_at IS NULL
             ORDER BY created_at DESC;
            """;
        command.Parameters.AddWithValue("$userId", userId.ToString("D"));

        var result = new List<NotificationChannel>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add(ReadChannel(reader));
        }

        return result;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<NotificationChannel>> ListEnabledDefaultsAsync(
        Guid userId,
        CancellationToken cancellationToken)
        => ListFilteredAsync(userId, null, defaultsOnly: true, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<NotificationChannel>> ListEnabledByIdsAsync(
        Guid userId,
        IReadOnlyCollection<Guid> channelIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(channelIds);
        return channelIds.Count == 0
            ? Task.FromResult<IReadOnlyList<NotificationChannel>>([])
            : ListFilteredAsync(userId, channelIds.Distinct().ToArray(), defaultsOnly: false, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<NotificationChannel?> GetAsync(
        Guid userId,
        Guid channelId,
        CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT {SelectColumns}
             FROM notification_channels
             WHERE id = $id
               AND user_id = $userId
               AND deleted_at IS NULL;
            """;
        command.Parameters.AddWithValue("$id", channelId.ToString("D"));
        command.Parameters.AddWithValue("$userId", userId.ToString("D"));

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? ReadChannel(reader) : null;
    }

    /// <inheritdoc />
    public async Task<NotificationChannel> CreateAsync(
        NotificationChannel channel,
        CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO notification_channels(
                id, user_id, name, notification_source_name, provider, protected_config, config_hint, privacy_level,
                enabled, is_default, created_at, updated_at)
            VALUES(
                $id, $userId, $name, $notificationSourceName, $provider, $protectedConfig, $configHint, $privacyLevel,
                $enabled, $isDefault, $createdAt, $updatedAt);
            """;
        command.Parameters.AddWithValue("$id", channel.Id.ToString("D"));
        command.Parameters.AddWithValue("$userId", channel.UserId.ToString("D"));
        command.Parameters.AddWithValue("$name", channel.Name);
        command.Parameters.AddWithValue("$notificationSourceName", channel.NotificationSourceName);
        command.Parameters.AddWithValue("$provider", channel.Provider);
        command.Parameters.AddWithValue("$protectedConfig", channel.ProtectedConfig);
        command.Parameters.AddWithValue("$configHint", (object?)channel.ConfigHint ?? DBNull.Value);
        command.Parameters.AddWithValue("$privacyLevel", (int)channel.PrivacyLevel);
        command.Parameters.AddWithValue("$enabled", channel.Enabled ? 1 : 0);
        command.Parameters.AddWithValue("$isDefault", channel.IsDefault ? 1 : 0);
        command.Parameters.AddWithValue("$createdAt", FormatUtc(channel.CreatedAt));
        command.Parameters.AddWithValue("$updatedAt", FormatUtc(channel.UpdatedAt));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        return channel;
    }

    /// <inheritdoc />
    public async Task<bool> UpdateAsync(
        Guid userId,
        NotificationChannel channel,
        CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE notification_channels
               SET name = $name,
                   notification_source_name = $notificationSourceName,
                   protected_config = $protectedConfig,
                   config_hint = $configHint,
                   privacy_level = $privacyLevel,
                   enabled = $enabled,
                   is_default = $isDefault,
                   updated_at = $updatedAt
             WHERE id = $id
               AND user_id = $userId
               AND deleted_at IS NULL;
            """;
        command.Parameters.AddWithValue("$id", channel.Id.ToString("D"));
        command.Parameters.AddWithValue("$userId", userId.ToString("D"));
        command.Parameters.AddWithValue("$name", channel.Name);
        command.Parameters.AddWithValue("$notificationSourceName", channel.NotificationSourceName);
        command.Parameters.AddWithValue("$protectedConfig", channel.ProtectedConfig);
        command.Parameters.AddWithValue("$configHint", (object?)channel.ConfigHint ?? DBNull.Value);
        command.Parameters.AddWithValue("$privacyLevel", (int)channel.PrivacyLevel);
        command.Parameters.AddWithValue("$enabled", channel.Enabled ? 1 : 0);
        command.Parameters.AddWithValue("$isDefault", channel.IsDefault ? 1 : 0);
        command.Parameters.AddWithValue("$updatedAt", FormatUtc(channel.UpdatedAt));
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
    }

    /// <inheritdoc />
    public async Task<bool> RecordHealthAsync(
        Guid userId,
        Guid channelId,
        bool succeeded,
        bool isTest,
        DateTimeOffset attemptedAt,
        string? errorCode,
        CancellationToken cancellationToken)
    {
        if (succeeded && errorCode is not null)
        {
            throw new ArgumentException("A successful health result cannot include an error code.", nameof(errorCode));
        }

        if (!succeeded && string.IsNullOrWhiteSpace(errorCode))
        {
            throw new ArgumentException("A failed health result requires a redacted error code.", nameof(errorCode));
        }

        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE notification_channels
               SET last_test_at = CASE WHEN $isTest = 1 THEN $attemptedAt ELSE last_test_at END,
                   last_success_at = CASE WHEN $succeeded = 1 THEN $attemptedAt ELSE last_success_at END,
                   last_failure_at = CASE WHEN $succeeded = 0 THEN $attemptedAt ELSE last_failure_at END,
                   last_error_code = CASE WHEN $succeeded = 1 THEN NULL ELSE $errorCode END
             WHERE id = $id
               AND user_id = $userId
               AND deleted_at IS NULL;
            """;
        command.Parameters.AddWithValue("$id", channelId.ToString("D"));
        command.Parameters.AddWithValue("$userId", userId.ToString("D"));
        command.Parameters.AddWithValue("$succeeded", succeeded ? 1 : 0);
        command.Parameters.AddWithValue("$isTest", isTest ? 1 : 0);
        command.Parameters.AddWithValue("$attemptedAt", FormatUtc(attemptedAt));
        command.Parameters.AddWithValue("$errorCode", (object?)errorCode ?? DBNull.Value);
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
    }

    /// <inheritdoc />
    public async Task<bool> DeleteAsync(
        Guid userId,
        Guid channelId,
        CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE notification_channels
               SET enabled = 0,
                   is_default = 0,
                   protected_config = '',
                   config_hint = NULL,
                   deleted_at = $deletedAt,
                   updated_at = $deletedAt
             WHERE id = $id
               AND user_id = $userId
               AND deleted_at IS NULL;
            """;
        command.Parameters.AddWithValue("$id", channelId.ToString("D"));
        command.Parameters.AddWithValue("$userId", userId.ToString("D"));
        command.Parameters.AddWithValue("$deletedAt", FormatUtc(DateTimeOffset.UtcNow));
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
    }

    private static NotificationChannel ReadChannel(SqliteDataReader reader) => new()
    {
        Id = Guid.Parse(reader.GetString(0)),
        UserId = Guid.Parse(reader.GetString(1)),
        Name = reader.GetString(2),
        NotificationSourceName = reader.GetString(3),
        Provider = reader.GetString(4),
        ProtectedConfig = reader.GetString(5),
        ConfigHint = reader.IsDBNull(6) ? null : reader.GetString(6),
        PrivacyLevel = (PrivacyLevel)reader.GetInt32(7),
        Enabled = reader.GetInt32(8) == 1,
        IsDefault = reader.GetInt32(9) == 1,
        CreatedAt = ParseUtc(reader.GetString(10)),
        UpdatedAt = ParseUtc(reader.GetString(11)),
        LastTestAt = ReadNullableUtc(reader, 12),
        LastSuccessAt = ReadNullableUtc(reader, 13),
        LastFailureAt = ReadNullableUtc(reader, 14),
        LastErrorCode = reader.IsDBNull(15) ? null : reader.GetString(15)
    };

    private static string FormatUtc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseUtc(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime();

    private static DateTimeOffset? ReadNullableUtc(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : ParseUtc(reader.GetString(ordinal));

    private async Task<IReadOnlyList<NotificationChannel>> ListFilteredAsync(
        Guid userId,
        IReadOnlyList<Guid>? channelIds,
        bool defaultsOnly,
        CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        var idFilter = string.Empty;
        if (channelIds is not null)
        {
            var parameterNames = channelIds.Select((_, index) => "$channelId" + index).ToArray();
            idFilter = $" AND id IN ({string.Join(", ", parameterNames)})";
            for (var index = 0; index < channelIds.Count; index++)
            {
                command.Parameters.AddWithValue(parameterNames[index], channelIds[index].ToString("D"));
            }
        }

        var defaultFilter = defaultsOnly ? " AND is_default = 1" : string.Empty;
        command.CommandText = $"""
            SELECT {SelectColumns}
              FROM notification_channels
             WHERE user_id = $userId
               AND enabled = 1{defaultFilter}{idFilter}
               AND deleted_at IS NULL
             ORDER BY created_at, id;
            """;
        command.Parameters.AddWithValue("$userId", userId.ToString("D"));
        var result = new List<NotificationChannel>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add(ReadChannel(reader));
        }

        return result;
    }
}
