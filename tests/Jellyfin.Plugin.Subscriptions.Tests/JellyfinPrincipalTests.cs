using System.Security.Claims;
using Jellyfin.Plugin.Subscriptions.Api;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class JellyfinPrincipalTests
{
    [Fact]
    public void TryGetUserId_ReadsExactJellyfinClaimFromAuthenticatedPrincipal()
    {
        var identity = new ClaimsIdentity(
            [new Claim("Jellyfin-UserId", TestData.UserId.ToString("N"))],
            "Jellyfin");

        var success = JellyfinPrincipal.TryGetUserId(new ClaimsPrincipal(identity), out var userId);

        Assert.True(success);
        Assert.Equal(TestData.UserId, userId);
    }

    [Fact]
    public void TryGetUserId_FailsClosedForUnauthenticatedIdentity()
    {
        var identity = new ClaimsIdentity([new Claim("Jellyfin-UserId", TestData.UserId.ToString("N"))]);

        var success = JellyfinPrincipal.TryGetUserId(new ClaimsPrincipal(identity), out var userId);

        Assert.False(success);
        Assert.Equal(Guid.Empty, userId);
    }
}
