using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class NotificationSourceTests
{
    [Theory]
    [InlineData("Jellyfin", "Jellyfin")]
    [InlineData("  我的   影院  ", "我的 影院")]
    public void TryNormalize_AcceptsSafeNames(string value, string expected)
    {
        Assert.True(NotificationSource.TryNormalize(value, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("123456789012345678901234567890123")]
    [InlineData("影院\u0001通知")]
    public void TryNormalize_RejectsUnsafeNames(string value)
    {
        Assert.False(NotificationSource.TryNormalize(value, out _));
    }
}
