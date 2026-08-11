namespace Jellyfin.Plugin.Subscriptions.Web;

/// <summary>An exact original/patched Jellyfin Web index pair accepted by the safe installer.</summary>
public sealed record WebEnhancerCompatibilityProfile(
    string JellyfinWebVersion,
    string OriginalIndexSha256,
    string PatchedIndexSha256);

/// <summary>Compile-time Web profiles for the Jellyfin ABI-specific package.</summary>
public static class JellyfinWebCompatibility
{
    /// <summary>Gets the exact Web builds accepted by this package.</summary>
    public static IReadOnlyList<WebEnhancerCompatibilityProfile> Profiles { get; } =
#if JELLYFIN_10_9
    [
        new(
            "10.9.10",
            "8904f0e98e0c4ebdd5d5f33414c9bf0043327fba8f8d1f103a3e689493ed2df2",
            "0f915516d0611b722a817216d349e1020a1513831500ec89049e5855158a508e")
    ];
#elif JELLYFIN_10_10
    [
        new(
            "10.10.7",
            "e73934ffd4cd25490a39ccfc2701f56a9c3ff9f759f1f89eb0d5b6a222cd8d6f",
            "9f215cd2b5fdbfc5c56a29d1e61e15a962522a4f0e553a7072088cb559889817")
    ];
#elif JELLYFIN_10_11
    [
        new(
            "10.11.11",
            WebEnhancerInstaller.SupportedIndexSha256,
            WebEnhancerInstaller.SupportedPatchedIndexSha256)
    ];
#endif
}
