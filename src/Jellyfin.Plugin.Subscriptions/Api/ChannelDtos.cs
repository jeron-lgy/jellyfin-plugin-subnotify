using System.ComponentModel.DataAnnotations;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Api;

/// <summary>A nonsecret notification-channel response.</summary>
public sealed record NotificationChannelResponse(
    Guid Id,
    string Name,
    string NotificationSourceName,
    string Provider,
    string? ConfigHint,
    PrivacyLevel PrivacyLevel,
    bool Enabled,
    bool IsDefault,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string HealthStatus,
    DateTimeOffset? LastTestAt,
    DateTimeOffset? LastSuccessAt,
    DateTimeOffset? LastFailureAt,
    string? LastErrorCode);

/// <summary>Reports how many current-user subscriptions gained a channel override.</summary>
public sealed record ApplyChannelToSubscriptionsResponse(int UpdatedSubscriptions);

/// <summary>A current-user channel creation request. UserId is intentionally absent.</summary>
public sealed record CreateNotificationChannelRequest
{
    /// <summary>Gets the display name.</summary>
    [Required]
    [StringLength(128, MinimumLength = 1)]
    public required string Name { get; init; }

    /// <summary>Gets the source name displayed at the start of notification titles.</summary>
    [StringLength(NotificationSource.MaximumLength, MinimumLength = 1)]
    public string NotificationSourceName { get; init; } = NotificationSource.DefaultName;

    /// <summary>Gets the stable provider key.</summary>
    [Required]
    [StringLength(64, MinimumLength = 1)]
    public required string Provider { get; init; }

    /// <summary>Gets provider configuration, protected before persistence.</summary>
    [Required]
    public required IReadOnlyDictionary<string, string> Configuration { get; init; }

    /// <summary>Gets the channel privacy policy.</summary>
    public required PrivacyLevel PrivacyLevel { get; init; }

    /// <summary>Gets whether the channel participates in default routing.</summary>
    public bool IsDefault { get; init; }
}

/// <summary>Updates a current-user channel without ever returning its protected configuration.</summary>
public sealed record UpdateNotificationChannelRequest
{
    /// <summary>Gets the display name.</summary>
    [Required]
    [StringLength(128, MinimumLength = 1)]
    public required string Name { get; init; }

    /// <summary>Gets the source name displayed at the start of notification titles.</summary>
    [StringLength(NotificationSource.MaximumLength, MinimumLength = 1)]
    public string NotificationSourceName { get; init; } = NotificationSource.DefaultName;

    /// <summary>Gets an optional replacement configuration; null preserves the existing secret.</summary>
    public IReadOnlyDictionary<string, string>? Configuration { get; init; }

    /// <summary>Gets the channel privacy policy.</summary>
    public required PrivacyLevel PrivacyLevel { get; init; }

    /// <summary>Gets whether delivery through this channel is enabled.</summary>
    public bool Enabled { get; init; }

    /// <summary>Gets whether this channel participates in default routing.</summary>
    public bool IsDefault { get; init; }
}
