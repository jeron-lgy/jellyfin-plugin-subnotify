using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Events;

namespace Jellyfin.Plugin.Subscriptions.Data;

/// <summary>Reads aggregate, nonsecret operational counters for administrators.</summary>
public interface ISubscriptionDiagnosticsRepository
{
    /// <summary>Gets a point-in-time diagnostic snapshot.</summary>
    Task<SubscriptionDiagnosticsSnapshot> GetAsync(CancellationToken cancellationToken);
}

/// <summary>Aggregate database state without user, target, URL, token or payload data.</summary>
public sealed record SubscriptionDiagnosticsSnapshot(
    int SubscriptionCount,
    int EnabledSubscriptionCount,
    int ChannelCount,
    int EnabledChannelCount,
    int DeliveryCount,
    IReadOnlyDictionary<DeliveryStatus, int> DeliveriesByStatus,
    int DueDeliveryCount,
    int EventCount,
    IReadOnlyDictionary<MediaEventStatus, int> EventsByStatus,
    int DueEventCount,
    IReadOnlyList<MediaEventDiagnosticEntry> RecentEvents);

/// <summary>A recent media-event processing row without item, user or payload identity.</summary>
public sealed record MediaEventDiagnosticEntry(
    SupportedMediaKind MediaKind,
    MediaEventStatus Status,
    int AttemptCount,
    DateTimeOffset CollectedAt,
    DateTimeOffset NextAttemptAt,
    DateTimeOffset? CompletedAt,
    string? OutcomeCode);
