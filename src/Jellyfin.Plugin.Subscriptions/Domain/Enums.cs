namespace Jellyfin.Plugin.Subscriptions.Domain;

/// <summary>A subscription target type.</summary>
public enum SubscriptionTargetType
{
    /// <summary>An actor/person.</summary>
    Actor = 0,

    /// <summary>A Jellyfin media library.</summary>
    Library = 1,

    /// <summary>An exact, case-insensitive tag.</summary>
    Tag = 2
}

/// <summary>The media-library scope of a subscription.</summary>
public enum SubscriptionScopeType
{
    /// <summary>Only one explicitly selected library.</summary>
    Library = 0,

    /// <summary>All libraries the current user is authorized to access at evaluation time.</summary>
    AllAuthorizedLibraries = 1
}

/// <summary>Privacy applied independently to each notification channel.</summary>
public enum PrivacyLevel
{
    /// <summary>Full media details may be used.</summary>
    Full = 0,

    /// <summary>Images and nonessential sensitive fields are removed.</summary>
    Private = 1,

    /// <summary>No actor, title, image, library, tag or match detail is exposed.</summary>
    HighlyPrivate = 2
}

/// <summary>Persisted delivery lifecycle states.</summary>
public enum DeliveryStatus
{
    /// <summary>Ready to send.</summary>
    Pending = 0,

    /// <summary>Currently leased by a dispatcher.</summary>
    Sending = 1,

    /// <summary>Sent successfully.</summary>
    Sent = 2,

    /// <summary>Will be retried at a bounded future time.</summary>
    Retry = 3,

    /// <summary>Permanently failed or exhausted retries.</summary>
    Failed = 4,

    /// <summary>Skipped because authorization or configuration changed.</summary>
    Skipped = 5
}

/// <summary>Media kinds supported in V1.</summary>
public enum SupportedMediaKind
{
    /// <summary>A movie.</summary>
    Movie = 0,

    /// <summary>A television episode.</summary>
    Episode = 1
}
