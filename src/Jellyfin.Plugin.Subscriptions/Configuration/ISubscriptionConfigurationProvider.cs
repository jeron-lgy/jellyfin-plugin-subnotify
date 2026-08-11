using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Configuration;

/// <summary>Provides the current administrator-controlled plugin configuration.</summary>
public interface ISubscriptionConfigurationProvider
{
    /// <summary>Gets the current configuration, or <see langword="null"/> before the plugin is initialized.</summary>
    SubscriptionRuntimeOptions? Current { get; }
}

/// <summary>An immutable, host-independent snapshot used by background services.</summary>
public sealed record SubscriptionRuntimeOptions
{
    /// <summary>Gets whether subscriptions are enabled.</summary>
    public required bool Enabled { get; init; }

    /// <summary>Gets whether every otherwise-authorized user is allowed.</summary>
    public required bool AllowAllAuthorizedUsers { get; init; }

    /// <summary>Gets explicitly allowed Jellyfin user IDs.</summary>
    public required IReadOnlyList<string> AllowedUserIds { get; init; }

    /// <summary>Gets enabled subscription target types.</summary>
    public required IReadOnlyList<SubscriptionTargetType> AllowedTargetTypes { get; init; }

    /// <summary>Gets provider keys users may route to.</summary>
    public required IReadOnlyList<string> AllowedProviders { get; init; }

    /// <summary>Gets the post-event metadata delay.</summary>
    public required int MetadataDelaySeconds { get; init; }

    /// <summary>Gets the maximum number of metadata resolution attempts.</summary>
    public required int MaxMetadataAttempts { get; init; }

    /// <summary>Gets the logical aggregation window.</summary>
    public required int BatchWindowSeconds { get; init; }

    /// <summary>Gets the maximum number of bounded delivery attempts.</summary>
    public required int MaxDeliveryAttempts { get; init; }

    /// <summary>Gets the maximum number of subscriptions per user.</summary>
    public required int MaxSubscriptionsPerUser { get; init; }

    /// <summary>Gets whether exact-version Web enhancer installation is enabled.</summary>
    public required bool EnableWebEnhancer { get; init; }

    /// <summary>Gets an optional Jellyfin Web root override.</summary>
    public required string WebRootPath { get; init; }

    /// <summary>Creates a detached snapshot of a Jellyfin plugin configuration.</summary>
    public static SubscriptionRuntimeOptions From(PluginConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return new SubscriptionRuntimeOptions
        {
            Enabled = configuration.Enabled,
            AllowAllAuthorizedUsers = configuration.AllowAllAuthorizedUsers,
            AllowedUserIds = [.. configuration.AllowedUserIds],
            AllowedTargetTypes = [.. configuration.AllowedTargetTypes],
            AllowedProviders = [.. configuration.AllowedProviders],
            MetadataDelaySeconds = configuration.MetadataDelaySeconds,
            MaxMetadataAttempts = configuration.MaxMetadataAttempts,
            BatchWindowSeconds = configuration.BatchWindowSeconds,
            MaxDeliveryAttempts = configuration.MaxDeliveryAttempts,
            MaxSubscriptionsPerUser = configuration.MaxSubscriptionsPerUser,
            EnableWebEnhancer = configuration.EnableWebEnhancer,
            WebRootPath = configuration.WebRootPath
        };
    }
}

/// <summary>Reads configuration from the active Jellyfin plugin instance.</summary>
public sealed class PluginSubscriptionConfigurationProvider : ISubscriptionConfigurationProvider
{
    /// <inheritdoc />
    public SubscriptionRuntimeOptions? Current => Plugin.Instance is { } plugin
        ? SubscriptionRuntimeOptions.From(plugin.Configuration)
        : null;
}
