using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Events;

/// <summary>A durable inbox separating Jellyfin scan callbacks from plugin processing.</summary>
public interface IEventQueue
{
    /// <summary>Persists an event using one short synchronous write from Jellyfin's event callback.</summary>
    bool TryEnqueue(QueuedMediaEvent mediaEvent, DateTimeOffset processAfter);

    /// <summary>Atomically recovers expired leases and leases due events.</summary>
    Task<IReadOnlyList<DurableMediaEvent>> LeaseDueAsync(
        int limit,
        DateTimeOffset now,
        TimeSpan leaseDuration,
        int maximumAttempts,
        CancellationToken cancellationToken);

    /// <summary>Marks a leased event complete with a safe outcome code.</summary>
    Task<bool> MarkCompletedAsync(
        Guid eventId,
        DateTimeOffset completedAt,
        string outcomeCode,
        CancellationToken cancellationToken);

    /// <summary>Returns a leased event to retry, or makes it terminal when attempts are exhausted.</summary>
    Task<MediaEventStatus?> MarkFailedAttemptAsync(
        Guid eventId,
        int maximumAttempts,
        DateTimeOffset nextAttemptAt,
        DateTimeOffset failedAt,
        string errorCode,
        CancellationToken cancellationToken);

    /// <summary>Prunes terminal diagnostic rows older than the retention cutoff.</summary>
    Task<int> PruneTerminalBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);
}

/// <summary>A minimal copy of an ItemAdded event.</summary>
public sealed record QueuedMediaEvent(
    Guid ItemId,
    SupportedMediaKind Kind,
    DateTimeOffset CollectedAt);

/// <summary>A durable event leased for background processing.</summary>
public sealed record DurableMediaEvent(
    Guid EventId,
    Guid ItemId,
    SupportedMediaKind Kind,
    DateTimeOffset CollectedAt,
    int AttemptCount);

/// <summary>Durable event inbox states.</summary>
public enum MediaEventStatus
{
    /// <summary>Waiting for its first processing attempt.</summary>
    Pending = 0,

    /// <summary>Leased by a worker.</summary>
    Processing = 1,

    /// <summary>Waiting for another processing attempt.</summary>
    Retry = 2,

    /// <summary>Successfully evaluated, whether or not it matched subscriptions.</summary>
    Completed = 3,

    /// <summary>Attempts were exhausted.</summary>
    Failed = 4
}
