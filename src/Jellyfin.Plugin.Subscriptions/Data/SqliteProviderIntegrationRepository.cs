using System.Globalization;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Data;

/// <summary>SQLite provider integration persistence.</summary>
public sealed class SqliteProviderIntegrationRepository : IProviderIntegrationRepository
{
    private readonly ISubscriptionDbConnectionFactory _connectionFactory;

    /// <summary>Initializes the repository.</summary>
    public SqliteProviderIntegrationRepository(ISubscriptionDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    /// <inheritdoc />
    public async Task<ProviderIntegration?> GetAsync(string provider, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT provider, protected_config, config_hint, enabled, created_at, updated_at
              FROM provider_integrations
             WHERE provider = $provider;
            """;
        command.Parameters.AddWithValue("$provider", NormalizeProvider(provider));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return new ProviderIntegration
        {
            Provider = reader.GetString(0),
            ProtectedConfig = reader.GetString(1),
            ConfigHint = reader.IsDBNull(2) ? null : reader.GetString(2),
            Enabled = reader.GetInt32(3) == 1,
            CreatedAt = ParseUtc(reader.GetString(4)),
            UpdatedAt = ParseUtc(reader.GetString(5))
        };
    }

    /// <inheritdoc />
    public async Task UpsertAsync(ProviderIntegration integration, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integration);
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO provider_integrations(
                provider, protected_config, config_hint, enabled, created_at, updated_at)
            VALUES($provider, $protectedConfig, $configHint, $enabled, $createdAt, $updatedAt)
            ON CONFLICT(provider) DO UPDATE SET
                protected_config = excluded.protected_config,
                config_hint = excluded.config_hint,
                enabled = excluded.enabled,
                updated_at = excluded.updated_at;
            """;
        command.Parameters.AddWithValue("$provider", NormalizeProvider(integration.Provider));
        command.Parameters.AddWithValue("$protectedConfig", integration.ProtectedConfig);
        command.Parameters.AddWithValue("$configHint", (object?)integration.ConfigHint ?? DBNull.Value);
        command.Parameters.AddWithValue("$enabled", integration.Enabled ? 1 : 0);
        command.Parameters.AddWithValue("$createdAt", FormatUtc(integration.CreatedAt));
        command.Parameters.AddWithValue("$updatedAt", FormatUtc(integration.UpdatedAt));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> DeleteAsync(string provider, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        await using var connection = await _connectionFactory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM provider_integrations WHERE provider = $provider;";
        command.Parameters.AddWithValue("$provider", NormalizeProvider(provider));
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
    }

    private static string NormalizeProvider(string provider) => provider.Trim().ToLowerInvariant();

    private static string FormatUtc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseUtc(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime();
}
