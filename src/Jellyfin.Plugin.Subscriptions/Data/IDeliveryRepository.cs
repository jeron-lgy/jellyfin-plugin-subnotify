using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Data;

/// <summary>Persists and atomically leases durable notification deliveries.</summary>
public interface IDeliveryRepository
{
    /// <summary>Gets one delivery by its internal ID.</summary>
    Task<Delivery?> GetAsync(Guid deliveryId, CancellationToken cancellationToken);

    /// <summary>Lists recent nonsecret delivery history owned by one user.</summary>
    Task<IReadOnlyList<DeliveryHistoryEntry>> ListForUserAsync(
        Guid userId,
        int limit,
        int offset,
        CancellationToken cancellationToken);

    /// <summary>Creates a delivery, returning false when its idempotency key already exists.</summary>
    Task<bool> TryCreateAsync(Delivery delivery, CancellationToken cancellationToken);

    /// <summary>Atomically leases due deliveries and recovers expired leases.</summary>
    Task<IReadOnlyList<Delivery>> LeaseDueAsync(
        int limit,
        DateTimeOffset now,
        TimeSpan leaseDuration,
        int maximumAttempts,
        CancellationToken cancellationToken);

    /// <summary>Marks a leased delivery sent.</summary>
    Task<bool> MarkSentAsync(Guid deliveryId, DateTimeOffset sentAt, CancellationToken cancellationToken);

    /// <summary>Schedules a bounded retry or marks the delivery failed when attempts are exhausted.</summary>
    Task<DeliveryStatus?> MarkFailedAttemptAsync(
        Guid deliveryId,
        int maximumAttempts,
        DateTimeOffset nextAttemptAt,
        string errorSummary,
        CancellationToken cancellationToken);

    /// <summary>Marks a leased delivery skipped after a safe authorization or configuration decision.</summary>
    Task<bool> MarkSkippedAsync(Guid deliveryId, string reason, CancellationToken cancellationToken);

    /// <summary>Safely resets a terminal user-owned delivery for dispatcher revalidation.</summary>
    Task<bool> RetryAsync(
        Guid userId,
        Guid deliveryId,
        DateTimeOffset retryAt,
        CancellationToken cancellationToken);
}

/// <summary>A nonsecret current-user delivery history row.</summary>
public sealed record DeliveryHistoryEntry(
    Guid Id,
    string ChannelName,
    string Provider,
    DeliveryStatus Status,
    int AttemptCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SentAt,
    DateTimeOffset? NextAttemptAt,
    string? ErrorCode,
    string MatchedSubscriptionsJson);
