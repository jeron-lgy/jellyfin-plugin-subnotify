namespace Jellyfin.Plugin.Subscriptions.Domain;

/// <summary>An administrator-owned, encrypted provider integration shared by user channels.</summary>
public sealed record ProviderIntegration
{
    /// <summary>Gets the stable provider key.</summary>
    public required string Provider { get; init; }

    /// <summary>Gets the protected provider configuration.</summary>
    public required string ProtectedConfig { get; init; }

    /// <summary>Gets a nonsecret configuration hint.</summary>
    public string? ConfigHint { get; init; }

    /// <summary>Gets whether the integration can be used.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Gets the creation time.</summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>Gets the last update time.</summary>
    public required DateTimeOffset UpdatedAt { get; init; }
}
