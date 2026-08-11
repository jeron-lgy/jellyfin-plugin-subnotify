using Jellyfin.Plugin.Subscriptions.Compatibility;
using Jellyfin.Plugin.Subscriptions.Web;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class JellyfinCompatibilityTests
{
    [Fact]
    public void CompileTimeTargetMatchesSelectedAbi()
    {
#if JELLYFIN_10_9
        Assert.Equal("10.9", JellyfinCompatibility.Abi);
        Assert.Equal("10.9.0", JellyfinCompatibility.MinimumServerVersion);
        Assert.Contains(JellyfinWebCompatibility.Profiles, profile => profile.JellyfinWebVersion == "10.9.10");
#elif JELLYFIN_10_10
        Assert.Equal("10.10", JellyfinCompatibility.Abi);
        Assert.Equal("10.10.0", JellyfinCompatibility.MinimumServerVersion);
        Assert.Contains(JellyfinWebCompatibility.Profiles, profile => profile.JellyfinWebVersion == "10.10.7");
#elif JELLYFIN_10_11
        Assert.Equal("10.11", JellyfinCompatibility.Abi);
        Assert.Equal("10.11.0", JellyfinCompatibility.MinimumServerVersion);
        Assert.Contains(JellyfinWebCompatibility.Profiles, profile => profile.JellyfinWebVersion == "10.11.11");
#else
#error A supported Jellyfin ABI compile constant is required.
#endif

        Assert.Contains(JellyfinCompatibility.Abi, JellyfinCompatibility.DisplayName, StringComparison.Ordinal);
        Assert.Single(JellyfinWebCompatibility.Profiles);
    }
}
