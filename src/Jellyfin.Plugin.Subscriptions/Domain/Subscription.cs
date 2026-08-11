namespace Jellyfin.Plugin.Subscriptions.Domain;

/// <summary>A user-owned subscription rule.</summary>
public sealed record Subscription
{
    /// <summary>Gets the subscription ID.</summary>
    public required Guid Id { get; init; }

    /// <summary>Gets the owning Jellyfin user ID.</summary>
    public required Guid UserId { get; init; }

    /// <summary>Gets the target type.</summary>
    public required SubscriptionTargetType TargetType { get; init; }

    /// <summary>Gets the stable Jellyfin ID, or normalized tag for Tag targets.</summary>
    public required string TargetId { get; init; }

    /// <summary>Gets the display name.</summary>
    public required string TargetName { get; init; }

    /// <summary>Gets an optional normalized actor name or normalized tag.</summary>
    public string? NormalizedName { get; init; }

    /// <summary>Gets serialized provider identities used for actor re-association.</summary>
    public string? ProviderIdsJson { get; init; }

    /// <summary>Gets the scope type.</summary>
    public required SubscriptionScopeType ScopeType { get; init; }

    /// <summary>Gets the library ID when scope type is Library.</summary>
    public Guid? ScopeLibraryId { get; init; }

    /// <summary>Gets whether matching is enabled.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Gets creation time in UTC.</summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>Gets last update time in UTC.</summary>
    public required DateTimeOffset UpdatedAt { get; init; }
}
