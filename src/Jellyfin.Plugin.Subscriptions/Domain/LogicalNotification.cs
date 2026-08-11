namespace Jellyfin.Plugin.Subscriptions.Domain;

/// <summary>A provider-neutral notification after rule aggregation.</summary>
public sealed record LogicalNotification
{
    /// <summary>Gets the user who owns the notification.</summary>
    public required Guid UserId { get; init; }

    /// <summary>Gets the stable aggregation key.</summary>
    public required string AggregateKey { get; init; }

    /// <summary>Gets the resolved media.</summary>
    public required ResolvedMedia Media { get; init; }

    /// <summary>Gets distinct matched subscriptions.</summary>
    public required IReadOnlyList<Subscription> MatchedSubscriptions { get; init; }
}

/// <summary>A privacy-filtered provider-neutral message.</summary>
public sealed record ComposedNotification(
    string Title,
    string Body,
    Uri? ImageUrl,
    Uri? ActionUrl);
