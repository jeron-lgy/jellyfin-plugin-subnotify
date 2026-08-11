namespace Jellyfin.Plugin.Subscriptions.Domain;

/// <summary>A user-owned outbound notification channel.</summary>
public sealed record NotificationChannel
{
    /// <summary>Gets the channel ID.</summary>
    public required Guid Id { get; init; }

    /// <summary>Gets the owning user ID.</summary>
    public required Guid UserId { get; init; }

    /// <summary>Gets the user-visible name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the source name displayed at the start of notification titles.</summary>
    public string NotificationSourceName { get; init; } = NotificationSource.DefaultName;

    /// <summary>Gets the stable provider key.</summary>
    public required string Provider { get; init; }

    /// <summary>Gets the protected provider configuration blob.</summary>
    public required string ProtectedConfig { get; init; }

    /// <summary>Gets a nonsecret display hint.</summary>
    public string? ConfigHint { get; init; }

    /// <summary>Gets the channel privacy policy.</summary>
    public required PrivacyLevel PrivacyLevel { get; init; }

    /// <summary>Gets whether delivery is enabled.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Gets whether this channel belongs to the user's default set.</summary>
    public bool IsDefault { get; init; }

    /// <summary>Gets creation time in UTC.</summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>Gets last update time in UTC.</summary>
    public required DateTimeOffset UpdatedAt { get; init; }

    /// <summary>Gets the last time the user explicitly tested this channel.</summary>
    public DateTimeOffset? LastTestAt { get; init; }

    /// <summary>Gets the last successful provider interaction.</summary>
    public DateTimeOffset? LastSuccessAt { get; init; }

    /// <summary>Gets the last failed provider interaction.</summary>
    public DateTimeOffset? LastFailureAt { get; init; }

    /// <summary>Gets the latest redacted provider error code.</summary>
    public string? LastErrorCode { get; init; }
}
