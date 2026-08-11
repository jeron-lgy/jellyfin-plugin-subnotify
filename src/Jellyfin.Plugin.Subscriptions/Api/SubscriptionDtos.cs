using System.ComponentModel.DataAnnotations;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Api;

/// <summary>A nonsecret, current-user subscription response.</summary>
public sealed record SubscriptionResponse(
    Guid Id,
    SubscriptionTargetType TargetType,
    string TargetId,
    string TargetName,
    SubscriptionScopeType ScopeType,
    Guid? ScopeLibraryId,
    bool Enabled,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>A create request. UserId is intentionally absent.</summary>
public sealed record CreateSubscriptionRequest
{
    /// <summary>Gets the target type.</summary>
    public required SubscriptionTargetType TargetType { get; init; }

    /// <summary>Gets a stable object ID or normalized tag.</summary>
    [Required]
    [StringLength(512, MinimumLength = 1)]
    public required string TargetId { get; init; }

    /// <summary>Gets a user-visible target name.</summary>
    [Required]
    [StringLength(512, MinimumLength = 1)]
    public required string TargetName { get; init; }

    /// <summary>Gets the requested scope.</summary>
    public required SubscriptionScopeType ScopeType { get; init; }

    /// <summary>Gets the current library for the default Actor/Tag scope.</summary>
    public Guid? ScopeLibraryId { get; init; }
}

/// <summary>Updates mutable fields of a current-user subscription.</summary>
public sealed record UpdateSubscriptionRequest
{
    /// <summary>Gets the requested scope.</summary>
    public required SubscriptionScopeType ScopeType { get; init; }

    /// <summary>Gets the selected library when the scope is library-specific.</summary>
    public Guid? ScopeLibraryId { get; init; }

    /// <summary>Gets whether matching and delivery are enabled.</summary>
    public required bool Enabled { get; init; }

    /// <summary>
    /// Gets optional current-user channel overrides. Null preserves the existing routing;
    /// an empty collection restores default-channel routing.
    /// </summary>
    public IReadOnlyList<Guid>? ChannelIds { get; init; }
}

/// <summary>Reports honest feature readiness to the Web enhancer.</summary>
public sealed record SubscriptionStatusResponse(
    bool Enabled,
    bool WriteApiReady,
    bool DeliveryReady,
    bool WebEnhancerReady,
    string WebEnhancerStatus,
    string? WebIndexHashPrefix,
    string CompatibilityTarget,
    IReadOnlyList<Providers.NotificationProviderDescriptor> Providers);

/// <summary>Replaces explicit channel routing for a subscription. UserId is intentionally absent.</summary>
public sealed record SetSubscriptionChannelsRequest
{
    /// <summary>Gets user-owned channel IDs. Empty restores default-channel routing.</summary>
    public required IReadOnlyList<Guid> ChannelIds { get; init; }
}
