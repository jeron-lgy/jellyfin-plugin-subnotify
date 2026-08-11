using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Core;

/// <summary>Applies a channel privacy policy before provider rendering.</summary>
public interface INotificationComposer
{
    /// <summary>Composes a privacy-filtered notification.</summary>
    ComposedNotification Compose(
        LogicalNotification notification,
        PrivacyLevel privacyLevel,
        string notificationSourceName);
}
