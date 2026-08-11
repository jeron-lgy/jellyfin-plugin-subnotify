using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;

namespace Jellyfin.SubNotify.Migration;

internal static class Program
{
    private const string NewApplicationName = "Jellyfin.SubNotify.f171de1e-4bc4-4e12-9f95-4579284c5095";
    private static readonly string?[] KnownOldApplicationNames =
    [
        null,
        "/",
        "/jellyfin",
        "/jellyfin/",
        "Jellyfin",
        "Jellyfin.Server"
    ];

    public static int Main(string[] args)
    {
        try
        {
            var options = Options.Parse(args);
            return options.Mode switch
            {
                "probe" => Probe(options),
                "migrate" => Migrate(options),
                _ => throw new ArgumentException("Mode must be probe or migrate.")
            };
        }
        catch (Exception exception) when (exception is not StackOverflowException)
        {
            Console.Error.WriteLine($"migration_failed type={exception.GetType().Name} message={SafeMessage(exception.Message)}");
            return 1;
        }
    }

    private static int Probe(Options options)
    {
        RequireFile(options.OldDatabasePath, "old database");
        RequireDirectory(options.OldKeyRingPath, "old key ring");

        using var oldDatabase = OpenReadOnly(options.OldDatabasePath!);
        EnsureSchemaVersion(oldDatabase, 8, "old");
        var oldData = LoadOldData(oldDatabase);
        EnsureExpectedCounts(oldData, options);
        var oldProvider = ResolveOldProvider(options.OldKeyRingPath!, options.OldApplicationName, oldData);

        Console.WriteLine(
            string.Create(
                CultureInfo.InvariantCulture,
                $"probe_ok old_application={DisplayApplicationName(oldProvider.ApplicationName)} subscriptions={oldData.Subscriptions.Count} active_channels={oldData.Channels.Count} active_links={oldData.Links.Count} integrations={oldData.IntegrationConfigs.Count}"));
        return 0;
    }

    private static int Migrate(Options options)
    {
        RequireFile(options.OldDatabasePath, "old database");
        RequireDirectory(options.OldKeyRingPath, "old key ring");
        RequireFile(options.NewDatabasePath, "new database copy");
        RequireDirectory(options.NewKeyRingPath, "new key ring");
        RequireFile(options.JellyfinDatabasePath, "Jellyfin database copy");

        using var oldDatabase = OpenReadOnly(options.OldDatabasePath!);
        EnsureSchemaVersion(oldDatabase, 8, "old");
        var oldData = LoadOldData(oldDatabase);
        EnsureExpectedCounts(oldData, options);
        var oldProvider = ResolveOldProvider(options.OldKeyRingPath!, options.OldApplicationName, oldData);

        using var jellyfinDatabase = OpenReadOnly(options.JellyfinDatabasePath!);
        ValidateJellyfinReferences(jellyfinDatabase, oldData);

        var newProvider = CreateProvider(options.NewKeyRingPath!, NewApplicationName);
        var newChannelProtector = CreateChannelProtector(newProvider);
        var newIntegrationProtector = CreateIntegrationProtector(newProvider);

        using var newDatabase = OpenReadWrite(options.NewDatabasePath!);
        EnsureSchemaVersion(newDatabase, 8, "new");
        EnsureEmptyUserData(newDatabase);
        SetDeleteJournalMode(newDatabase);

        using var transaction = newDatabase.BeginTransaction();
        InsertSubscriptions(newDatabase, transaction, oldData.Subscriptions);
        InsertChannels(newDatabase, transaction, oldData.Channels, oldProvider.ChannelProtector, newChannelProtector);
        InsertLinks(newDatabase, transaction, oldData.Links);
        transaction.Commit();

        VerifyMigratedData(newDatabase, oldData, newChannelProtector, newIntegrationProtector);
        CheckDatabaseIntegrity(newDatabase);

        Console.WriteLine(
            string.Create(
                CultureInfo.InvariantCulture,
                $"migration_ok old_application={DisplayApplicationName(oldProvider.ApplicationName)} subscriptions={oldData.Subscriptions.Count} channels={oldData.Channels.Count} links={oldData.Links.Count} privacy_normalized={oldData.Channels.Count(channel => channel.PrivacyLevel == 2)} provider_integrations_preserved={CountRows(newDatabase, "provider_integrations")}"));
        return 0;
    }

    private static OldData LoadOldData(SqliteConnection connection)
    {
        var subscriptions = new List<SubscriptionRow>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT id, user_id, target_type, target_id, target_name, normalized_name,
                       provider_ids_json, scope_type, scope_library_id, enabled, created_at, updated_at
                FROM subscriptions
                ORDER BY created_at, id;
                """;
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                subscriptions.Add(new SubscriptionRow(
                    reader.GetString(0),
                    reader.GetString(1),
                    reader.GetInt32(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetString(5),
                    NullableString(reader, 6),
                    reader.GetInt32(7),
                    NullableString(reader, 8),
                    reader.GetInt32(9),
                    reader.GetString(10),
                    reader.GetString(11)));
            }
        }

        var channels = new List<ChannelRow>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT id, user_id, name, provider, protected_config, config_hint,
                       privacy_level, enabled, is_default, created_at, updated_at,
                       notification_source_name
                FROM notification_channels
                WHERE deleted_at IS NULL
                ORDER BY created_at, id;
                """;
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                channels.Add(new ChannelRow(
                    reader.GetString(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    NullableString(reader, 5),
                    reader.GetInt32(6),
                    reader.GetInt32(7),
                    reader.GetInt32(8),
                    reader.GetString(9),
                    reader.GetString(10),
                    reader.GetString(11)));
            }
        }

        var activeChannelIds = channels.Select(channel => channel.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var subscriptionIds = subscriptions.Select(subscription => subscription.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var links = new List<SubscriptionChannelLink>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT subscription_id, channel_id FROM subscription_channels ORDER BY subscription_id, channel_id;";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var subscriptionId = reader.GetString(0);
                var channelId = reader.GetString(1);
                if (subscriptionIds.Contains(subscriptionId) && activeChannelIds.Contains(channelId))
                {
                    links.Add(new SubscriptionChannelLink(subscriptionId, channelId));
                }
            }
        }

        var integrationConfigs = new List<string>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT protected_config FROM provider_integrations WHERE enabled = 1 ORDER BY provider;";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                integrationConfigs.Add(reader.GetString(0));
            }
        }

        return new OldData(subscriptions, channels, links, integrationConfigs);
    }

    private static OldProvider ResolveOldProvider(string keyRingPath, string? requestedApplicationName, OldData data)
    {
        var candidates = requestedApplicationName is null
            ? KnownOldApplicationNames
            : [requestedApplicationName];

        foreach (var candidate in candidates)
        {
            try
            {
                var provider = CreateProvider(keyRingPath, candidate);
                var channelProtector = CreateChannelProtector(provider);
                var integrationProtector = CreateIntegrationProtector(provider);
                foreach (var channel in data.Channels)
                {
                    ValidateJsonObject(channelProtector.Unprotect(channel.ProtectedConfig));
                }

                foreach (var protectedConfig in data.IntegrationConfigs)
                {
                    ValidateJsonObject(integrationProtector.Unprotect(protectedConfig));
                }

                return new OldProvider(candidate, channelProtector);
            }
            catch (Exception exception) when (exception is CryptographicException or JsonException)
            {
                // Try the next known, non-secret application discriminator.
            }
        }

        throw new CryptographicException("No known old Data Protection application discriminator could decrypt every active configuration.");
    }

    private static IDataProtectionProvider CreateProvider(string keyRingPath, string? applicationName)
    {
        var directory = new DirectoryInfo(Path.GetFullPath(keyRingPath));
        return DataProtectionProvider.Create(
            directory,
            builder =>
            {
                builder.DisableAutomaticKeyGeneration();
                if (applicationName is not null)
                {
                    builder.SetApplicationName(applicationName);
                }
            });
    }

    private static IDataProtector CreateChannelProtector(IDataProtectionProvider provider) =>
        provider.CreateProtector("Jellyfin.Plugin.Subscriptions", "NotificationChannelConfig", "v1");

    private static IDataProtector CreateIntegrationProtector(IDataProtectionProvider provider) =>
        provider.CreateProtector("Jellyfin.Plugin.Subscriptions", "ProviderIntegrationConfig", "v1");

    private static void ValidateJellyfinReferences(SqliteConnection jellyfinDatabase, OldData data)
    {
        foreach (var userId in data.Subscriptions.Select(row => row.UserId)
                     .Concat(data.Channels.Select(row => row.UserId))
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            EnsureGuidExists(jellyfinDatabase, "Users", userId, "user");
        }

        foreach (var subscription in data.Subscriptions)
        {
            if (subscription.TargetType is 0 or 1)
            {
                EnsureGuidExists(jellyfinDatabase, "BaseItems", subscription.TargetId, "subscription target");
            }

            if (!string.IsNullOrWhiteSpace(subscription.ScopeLibraryId))
            {
                EnsureGuidExists(jellyfinDatabase, "BaseItems", subscription.ScopeLibraryId, "scope library");
            }
        }
    }

    private static void EnsureGuidExists(SqliteConnection connection, string table, string rawId, string label)
    {
        if (!Guid.TryParse(rawId, out var parsed))
        {
            throw new InvalidDataException($"An old {label} identifier is invalid.");
        }

        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT 1 FROM {table} WHERE Id = $id COLLATE NOCASE LIMIT 1;";
        command.Parameters.AddWithValue("$id", parsed.ToString("D", CultureInfo.InvariantCulture));
        if (command.ExecuteScalar() is null)
        {
            throw new InvalidDataException($"An old {label} no longer exists in Jellyfin.");
        }
    }

    private static void InsertSubscriptions(
        SqliteConnection connection,
        SqliteTransaction transaction,
        IReadOnlyList<SubscriptionRow> subscriptions)
    {
        foreach (var row in subscriptions)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO subscriptions (
                    id, user_id, target_type, target_id, target_name, normalized_name,
                    provider_ids_json, scope_type, scope_library_id, enabled, created_at, updated_at)
                VALUES (
                    $id, $userId, $targetType, $targetId, $targetName, $normalizedName,
                    $providerIdsJson, $scopeType, $scopeLibraryId, $enabled, $createdAt, $updatedAt);
                """;
            command.Parameters.AddWithValue("$id", row.Id);
            command.Parameters.AddWithValue("$userId", row.UserId);
            command.Parameters.AddWithValue("$targetType", row.TargetType);
            command.Parameters.AddWithValue("$targetId", row.TargetId);
            command.Parameters.AddWithValue("$targetName", row.TargetName);
            command.Parameters.AddWithValue("$normalizedName", row.NormalizedName);
            command.Parameters.AddWithValue("$providerIdsJson", DbValue(row.ProviderIdsJson));
            command.Parameters.AddWithValue("$scopeType", row.ScopeType);
            command.Parameters.AddWithValue("$scopeLibraryId", DbValue(row.ScopeLibraryId));
            command.Parameters.AddWithValue("$enabled", row.Enabled);
            command.Parameters.AddWithValue("$createdAt", row.CreatedAt);
            command.Parameters.AddWithValue("$updatedAt", row.UpdatedAt);
            command.ExecuteNonQuery();
        }
    }

    private static void InsertChannels(
        SqliteConnection connection,
        SqliteTransaction transaction,
        IReadOnlyList<ChannelRow> channels,
        IDataProtector oldProtector,
        IDataProtector newProtector)
    {
        foreach (var row in channels)
        {
            var plaintext = oldProtector.Unprotect(row.ProtectedConfig);
            ValidateJsonObject(plaintext);
            var reprotected = newProtector.Protect(plaintext);
            if (string.Equals(plaintext, reprotected, StringComparison.Ordinal))
            {
                throw new CryptographicException("A migrated channel was not encrypted.");
            }

            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO notification_channels (
                    id, user_id, name, provider, protected_config, config_hint,
                    privacy_level, enabled, is_default, created_at, updated_at,
                    deleted_at, last_test_at, last_success_at, last_failure_at,
                    last_error_code, notification_source_name)
                VALUES (
                    $id, $userId, $name, $provider, $protectedConfig, $configHint,
                    $privacyLevel, $enabled, $isDefault, $createdAt, $updatedAt,
                    NULL, NULL, NULL, NULL, NULL, $notificationSourceName);
                """;
            command.Parameters.AddWithValue("$id", row.Id);
            command.Parameters.AddWithValue("$userId", row.UserId);
            command.Parameters.AddWithValue("$name", row.Name);
            command.Parameters.AddWithValue("$provider", row.Provider);
            command.Parameters.AddWithValue("$protectedConfig", reprotected);
            command.Parameters.AddWithValue("$configHint", DbValue(row.ConfigHint));
            command.Parameters.AddWithValue("$privacyLevel", row.PrivacyLevel == 2 ? 1 : row.PrivacyLevel);
            command.Parameters.AddWithValue("$enabled", row.Enabled);
            command.Parameters.AddWithValue("$isDefault", row.IsDefault);
            command.Parameters.AddWithValue("$createdAt", row.CreatedAt);
            command.Parameters.AddWithValue("$updatedAt", row.UpdatedAt);
            command.Parameters.AddWithValue("$notificationSourceName", row.NotificationSourceName);
            command.ExecuteNonQuery();
        }
    }

    private static void InsertLinks(
        SqliteConnection connection,
        SqliteTransaction transaction,
        IReadOnlyList<SubscriptionChannelLink> links)
    {
        foreach (var link in links)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "INSERT INTO subscription_channels (subscription_id, channel_id) VALUES ($subscriptionId, $channelId);";
            command.Parameters.AddWithValue("$subscriptionId", link.SubscriptionId);
            command.Parameters.AddWithValue("$channelId", link.ChannelId);
            command.ExecuteNonQuery();
        }
    }

    private static void VerifyMigratedData(
        SqliteConnection connection,
        OldData expected,
        IDataProtector newProtector,
        IDataProtector integrationProtector)
    {
        if (CountRows(connection, "subscriptions") != expected.Subscriptions.Count
            || CountRows(connection, "notification_channels", "deleted_at IS NULL") != expected.Channels.Count
            || CountRows(connection, "subscription_channels") != expected.Links.Count)
        {
            throw new InvalidDataException("Migrated row counts do not match the validated source data.");
        }

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT protected_config FROM notification_channels WHERE deleted_at IS NULL;";
        using var reader = command.ExecuteReader();
        var decrypted = 0;
        while (reader.Read())
        {
            ValidateJsonObject(newProtector.Unprotect(reader.GetString(0)));
            decrypted++;
        }

        if (decrypted != expected.Channels.Count)
        {
            throw new CryptographicException("Not every migrated channel could be decrypted with the new key ring.");
        }

        VerifyNtfyCompatibility(connection, newProtector, integrationProtector);
    }

    private static void VerifyNtfyCompatibility(
        SqliteConnection connection,
        IDataProtector channelProtector,
        IDataProtector integrationProtector)
    {
        using var integrationCommand = connection.CreateCommand();
        integrationCommand.CommandText = "SELECT protected_config FROM provider_integrations WHERE provider = 'ntfy' AND enabled = 1 LIMIT 1;";
        var protectedIntegration = Convert.ToString(integrationCommand.ExecuteScalar(), CultureInfo.InvariantCulture);
        if (string.IsNullOrWhiteSpace(protectedIntegration))
        {
            throw new InvalidDataException("The destination ntfy integration is not configured.");
        }

        var integration = ReadJsonDictionary(integrationProtector.Unprotect(protectedIntegration));
        if (!integration.TryGetValue("baseUrl", out var integrationBaseUrl)
            || !Uri.TryCreate(integrationBaseUrl, UriKind.Absolute, out var integrationUri))
        {
            throw new InvalidDataException("The destination ntfy integration URL is invalid.");
        }

        using var channelCommand = connection.CreateCommand();
        channelCommand.CommandText = "SELECT protected_config FROM notification_channels WHERE provider = 'ntfy' AND deleted_at IS NULL;";
        using var reader = channelCommand.ExecuteReader();
        while (reader.Read())
        {
            var channel = ReadJsonDictionary(channelProtector.Unprotect(reader.GetString(0)));
            if (!channel.TryGetValue("baseUrl", out var channelBaseUrl)
                || !Uri.TryCreate(channelBaseUrl, UriKind.Absolute, out var channelUri)
                || Uri.Compare(
                    integrationUri,
                    channelUri,
                    UriComponents.SchemeAndServer,
                    UriFormat.SafeUnescaped,
                    StringComparison.OrdinalIgnoreCase) != 0)
            {
                throw new InvalidDataException("A migrated ntfy channel belongs to a different ntfy server.");
            }
        }
    }

    private static void CheckDatabaseIntegrity(SqliteConnection connection)
    {
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "PRAGMA integrity_check;";
            var result = Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture);
            if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("SQLite integrity_check did not return ok.");
            }
        }

        using (var command = connection.CreateCommand())
        {
            command.CommandText = "PRAGMA foreign_key_check;";
            using var reader = command.ExecuteReader();
            if (reader.Read())
            {
                throw new InvalidDataException("SQLite foreign_key_check found an invalid relationship.");
            }
        }
    }

    private static void EnsureEmptyUserData(SqliteConnection connection)
    {
        if (CountRows(connection, "subscriptions") != 0
            || CountRows(connection, "notification_channels") != 0
            || CountRows(connection, "subscription_channels") != 0
            || CountRows(connection, "deliveries") != 0
            || CountRows(connection, "media_event_inbox") != 0)
        {
            throw new InvalidOperationException("The destination database is no longer an empty Beta user-data target.");
        }
    }

    private static void EnsureExpectedCounts(OldData data, Options options)
    {
        if (data.Subscriptions.Count != options.ExpectedSubscriptions
            || data.Channels.Count != options.ExpectedChannels
            || data.Links.Count != options.ExpectedLinks)
        {
            throw new InvalidDataException(
                $"Validated source counts changed: subscriptions={data.Subscriptions.Count}, channels={data.Channels.Count}, links={data.Links.Count}.");
        }

        if (data.Channels.Any(channel => channel.ProtectedConfig.Length == 0))
        {
            throw new InvalidDataException("An active source channel has no encrypted configuration.");
        }
    }

    private static void EnsureSchemaVersion(SqliteConnection connection, int expected, string label)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT MAX(version) FROM schema_migrations;";
        var version = Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
        if (version != expected)
        {
            throw new InvalidDataException($"The {label} database schema is {version}, expected {expected}.");
        }
    }

    private static int CountRows(SqliteConnection connection, string table, string? where = null)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {table}" + (where is null ? ";" : $" WHERE {where};");
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static void SetDeleteJournalMode(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode=DELETE; PRAGMA foreign_keys=ON;";
        command.ExecuteNonQuery();
    }

    private static SqliteConnection OpenReadOnly(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.GetFullPath(path),
            Mode = SqliteOpenMode.ReadOnly
        }.ToString());
        connection.Open();
        return connection;
    }

    private static SqliteConnection OpenReadWrite(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.GetFullPath(path),
            Mode = SqliteOpenMode.ReadWrite
        }.ToString());
        connection.Open();
        return connection;
    }

    private static void ValidateJsonObject(string plaintext)
    {
        using var document = JsonDocument.Parse(plaintext);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("A protected configuration is not a JSON object.");
        }
    }

    private static Dictionary<string, string> ReadJsonDictionary(string plaintext) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(plaintext)
        ?? throw new JsonException("A protected configuration is empty.");

    private static object DbValue(string? value) => value is null ? DBNull.Value : value;

    private static string? NullableString(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    private static void RequireFile(string? path, string label)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            throw new FileNotFoundException($"The {label} was not found.");
        }
    }

    private static void RequireDirectory(string? path, string label)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            throw new DirectoryNotFoundException($"The {label} was not found.");
        }
    }

    private static string DisplayApplicationName(string? value) => value is null ? "default" : value;

    private static string SafeMessage(string value) =>
        string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim();

    private sealed record OldProvider(string? ApplicationName, IDataProtector ChannelProtector);

    private sealed record OldData(
        IReadOnlyList<SubscriptionRow> Subscriptions,
        IReadOnlyList<ChannelRow> Channels,
        IReadOnlyList<SubscriptionChannelLink> Links,
        IReadOnlyList<string> IntegrationConfigs);

    private sealed record SubscriptionRow(
        string Id,
        string UserId,
        int TargetType,
        string TargetId,
        string TargetName,
        string NormalizedName,
        string? ProviderIdsJson,
        int ScopeType,
        string? ScopeLibraryId,
        int Enabled,
        string CreatedAt,
        string UpdatedAt);

    private sealed record ChannelRow(
        string Id,
        string UserId,
        string Name,
        string Provider,
        string ProtectedConfig,
        string? ConfigHint,
        int PrivacyLevel,
        int Enabled,
        int IsDefault,
        string CreatedAt,
        string UpdatedAt,
        string NotificationSourceName);

    private sealed record SubscriptionChannelLink(string SubscriptionId, string ChannelId);

    private sealed record Options(
        string Mode,
        string? OldDatabasePath,
        string? OldKeyRingPath,
        string? NewDatabasePath,
        string? NewKeyRingPath,
        string? JellyfinDatabasePath,
        string? OldApplicationName,
        int ExpectedSubscriptions,
        int ExpectedChannels,
        int ExpectedLinks)
    {
        public static Options Parse(string[] args)
        {
            if (args.Length == 0 || args[0] is "-h" or "--help")
            {
                throw new ArgumentException(
                    "Usage: probe --old-db PATH --old-keys PATH | migrate --old-db PATH --old-keys PATH --new-db PATH --new-keys PATH --jellyfin-db PATH");
            }

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var index = 1; index < args.Length; index += 2)
            {
                if (index + 1 >= args.Length || !args[index].StartsWith("--", StringComparison.Ordinal))
                {
                    throw new ArgumentException("Every migration option must use --name value syntax.");
                }

                values[args[index][2..]] = args[index + 1];
            }

            return new Options(
                args[0].ToLowerInvariant(),
                Get(values, "old-db"),
                Get(values, "old-keys"),
                Get(values, "new-db"),
                Get(values, "new-keys"),
                Get(values, "jellyfin-db"),
                Get(values, "old-application-name"),
                GetInt(values, "expect-subscriptions", 12),
                GetInt(values, "expect-channels", 3),
                GetInt(values, "expect-links", 2));
        }

        private static string? Get(IReadOnlyDictionary<string, string> values, string key) =>
            values.TryGetValue(key, out var value) ? value : null;

        private static int GetInt(IReadOnlyDictionary<string, string> values, string key, int defaultValue) =>
            values.TryGetValue(key, out var value)
                ? int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture)
                : defaultValue;
    }
}
