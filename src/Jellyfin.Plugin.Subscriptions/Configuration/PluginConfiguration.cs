using Jellyfin.Plugin.Subscriptions.Domain;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Subscriptions.Configuration;

/// <summary>Administrator-controlled plugin settings.</summary>
public sealed class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Gets or sets whether user subscriptions are enabled.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Gets or sets whether all otherwise-authorized users are allowed.</summary>
    public bool AllowAllAuthorizedUsers { get; set; } = true;

    /// <summary>Gets or sets explicitly allowed Jellyfin user IDs when allow-all is disabled.</summary>
    public string[] AllowedUserIds { get; set; } = [];

    /// <summary>Gets or sets enabled target types.</summary>
    public SubscriptionTargetType[] AllowedTargetTypes { get; set; } =
        [SubscriptionTargetType.Actor, SubscriptionTargetType.Library, SubscriptionTargetType.Tag];

    /// <summary>Gets or sets provider keys that users may configure.</summary>
    public string[] AllowedProviders { get; set; } =
        ["generic_webhook", "feishu_webhook", "serverchan", "pushplus", "wxpusher", "ntfy"];

    /// <summary>Gets or sets the maximum subscriptions per user.</summary>
    public int MaxSubscriptionsPerUser { get; set; } = 250;

    /// <summary>Gets or sets the delay before metadata is resolved again.</summary>
    public int MetadataDelaySeconds { get; set; } = 45;

    /// <summary>Gets or sets the maximum metadata resolution attempts for a captured event.</summary>
    public int MaxMetadataAttempts { get; set; } = 6;

    /// <summary>Gets or sets the aggregation window.</summary>
    public int BatchWindowSeconds { get; set; } = 60;

    /// <summary>Gets or sets the maximum delivery attempts.</summary>
    public int MaxDeliveryAttempts { get; set; } = 3;

    /// <summary>Gets or sets whether the exact-version Jellyfin Web enhancer may be installed.</summary>
    public bool EnableWebEnhancer { get; set; } = true;

    /// <summary>Gets or sets an optional Jellyfin Web root override.</summary>
    public string WebRootPath { get; set; } = string.Empty;
}
