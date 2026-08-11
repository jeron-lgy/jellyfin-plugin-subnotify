using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Data;

/// <summary>Persists user-owned notification channels without exposing plaintext configuration.</summary>
public interface INotificationChannelRepository
{
    /// <summary>Lists channels owned by a user.</summary>
    Task<IReadOnlyList<NotificationChannel>> ListAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Lists the user's enabled default channels.</summary>
    Task<IReadOnlyList<NotificationChannel>> ListEnabledDefaultsAsync(
        Guid userId,
        CancellationToken cancellationToken);

    /// <summary>Lists enabled, user-owned channels restricted to the supplied IDs.</summary>
    Task<IReadOnlyList<NotificationChannel>> ListEnabledByIdsAsync(
        Guid userId,
        IReadOnlyCollection<Guid> channelIds,
        CancellationToken cancellationToken);

    /// <summary>Gets one channel only when it belongs to the supplied user.</summary>
    Task<NotificationChannel?> GetAsync(Guid userId, Guid channelId, CancellationToken cancellationToken);

    /// <summary>Creates a channel whose configuration is already protected.</summary>
    Task<NotificationChannel> CreateAsync(NotificationChannel channel, CancellationToken cancellationToken);

    /// <summary>Updates a non-deleted channel only when it belongs to the supplied user.</summary>
    Task<bool> UpdateAsync(Guid userId, NotificationChannel channel, CancellationToken cancellationToken);

    /// <summary>Records a nonsecret provider health result for a user-owned channel.</summary>
    Task<bool> RecordHealthAsync(
        Guid userId,
        Guid channelId,
        bool succeeded,
        bool isTest,
        DateTimeOffset attemptedAt,
        string? errorCode,
        CancellationToken cancellationToken);

    /// <summary>Soft-deletes a user-owned channel, scrubbing its protected configuration while retaining delivery history.</summary>
    Task<bool> DeleteAsync(Guid userId, Guid channelId, CancellationToken cancellationToken);
}
