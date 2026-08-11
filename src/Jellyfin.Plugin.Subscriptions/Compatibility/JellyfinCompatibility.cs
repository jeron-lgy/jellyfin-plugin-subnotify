namespace Jellyfin.Plugin.Subscriptions.Compatibility;

/// <summary>Compile-time Jellyfin host compatibility information exposed to diagnostics.</summary>
public static class JellyfinCompatibility
{
#if JELLYFIN_10_9
    /// <summary>The Jellyfin ABI family used by this build.</summary>
    public const string Abi = "10.9";

    /// <summary>The minimum supported server version used by this build.</summary>
    public const string MinimumServerVersion = "10.9.0";
#elif JELLYFIN_10_10
    /// <summary>The Jellyfin ABI family used by this build.</summary>
    public const string Abi = "10.10";

    /// <summary>The minimum supported server version used by this build.</summary>
    public const string MinimumServerVersion = "10.10.0";
#elif JELLYFIN_10_11
    /// <summary>The Jellyfin ABI family used by this build.</summary>
    public const string Abi = "10.11";

    /// <summary>The minimum supported server version used by this build.</summary>
    public const string MinimumServerVersion = "10.11.0";
#else
#error A supported Jellyfin ABI compile constant is required.
#endif

    /// <summary>A nonsecret human-readable compatibility label.</summary>
    public const string DisplayName = "Jellyfin Server " + MinimumServerVersion + "+ (" + Abi + ".x ABI)";
}
