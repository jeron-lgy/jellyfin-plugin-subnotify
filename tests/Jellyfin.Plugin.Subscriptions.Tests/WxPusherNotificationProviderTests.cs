using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Providers;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class WxPusherNotificationProviderTests
{
    [Fact]
    public async Task SendAsync_CombinesSharedAppTokenWithUserOwnedUid()
    {
        var apiClient = new CapturingApiClient();
        var provider = new WxPusherNotificationProvider(new StubIntegrationService("AT_abcdefgh12345678"), apiClient);

        await provider.SendAsync(
            new ComposedNotification("Title", "Body", null, null),
            new Dictionary<string, string> { ["uid"] = "UID_abcdefgh1234" },
            CancellationToken.None);

        Assert.Equal("AT_abcdefgh12345678", apiClient.AppToken);
        Assert.Equal("UID_abcdefgh1234", apiClient.Uid);
        Assert.Equal("WxPusher ····1234", provider.CreateConfigHint(
            new Dictionary<string, string> { ["uid"] = "UID_abcdefgh1234" }));
    }

    [Fact]
    public async Task SendAsync_FailsSafelyWhenAdministratorRemovedIntegration()
    {
        var provider = new WxPusherNotificationProvider(new StubIntegrationService(null), new CapturingApiClient());

        var exception = await Assert.ThrowsAsync<NotificationProviderException>(() => provider.SendAsync(
            new ComposedNotification("Title", "Body", null, null),
            new Dictionary<string, string> { ["uid"] = "UID_abcdefgh1234" },
            CancellationToken.None));

        Assert.Equal("wxpusher_admin_not_configured", exception.Code);
    }

    private sealed class StubIntegrationService(string? appToken) : IWxPusherIntegrationService
    {
        public string Key => "wxpusher";

        public Task<WxPusherIntegrationStatus> GetStatusAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new WxPusherIntegrationStatus(appToken is not null, appToken is not null, null, null));

        public Task<WxPusherIntegrationStatus> ConfigureAsync(string value, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> DeleteAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<string?> GetAppTokenAsync(CancellationToken cancellationToken) => Task.FromResult(appToken);

        public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) =>
            Task.FromResult(appToken is not null);
    }

    private sealed class CapturingApiClient : IWxPusherApiClient
    {
        public string? AppToken { get; private set; }

        public string? Uid { get; private set; }

        public Task<WxPusherQrCode> CreateQrCodeAsync(
            string appToken,
            string extra,
            int validTimeSeconds,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<string?> QueryScannedUidAsync(string code, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task SendAsync(
            string appToken,
            string uid,
            ComposedNotification notification,
            CancellationToken cancellationToken)
        {
            AppToken = appToken;
            Uid = uid;
            return Task.CompletedTask;
        }
    }
}
