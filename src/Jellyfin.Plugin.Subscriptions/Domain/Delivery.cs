namespace Jellyfin.Plugin.Subscriptions.Domain;

/// <summary>A durable outbound delivery record.</summary>
public sealed record Delivery
{
    /// <summary>Gets the delivery ID.</summary>
    public required Guid Id { get; init; }

    /// <summary>Gets the owning user ID.</summary>
    public required Guid UserId { get; init; }

    /// <summary>Gets the concrete media item ID when applicable.</summary>
    public Guid? ItemId { get; init; }

    /// <summary>Gets the stable logical aggregation key.</summary>
    public required string AggregateKey { get; init; }

    /// <summary>Gets the event type, currently ItemAdded.</summary>
    public required string EventType { get; init; }

    /// <summary>Gets the outbound channel.</summary>
    public required Guid ChannelId { get; init; }

    /// <summary>Gets serialized matched subscription IDs.</summary>
    public required string MatchedSubscriptionsJson { get; init; }

    /// <summary>Gets delivery status.</summary>
    public required DeliveryStatus Status { get; init; }

    /// <summary>Gets the bounded attempt count.</summary>
    public int AttemptCount { get; init; }

    /// <summary>Gets a redacted error summary.</summary>
    public string? ErrorSummary { get; init; }

    /// <summary>Gets creation time in UTC.</summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>Gets successful send time in UTC.</summary>
    public DateTimeOffset? SentAt { get; init; }

    /// <summary>Gets the next bounded retry time in UTC.</summary>
    public DateTimeOffset? NextAttemptAt { get; init; }

    /// <summary>Gets the current dispatch lease expiry in UTC.</summary>
    public DateTimeOffset? LeaseExpiresAt { get; init; }
}
