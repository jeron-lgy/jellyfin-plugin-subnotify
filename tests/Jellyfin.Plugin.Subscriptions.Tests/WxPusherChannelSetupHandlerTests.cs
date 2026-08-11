using System.Text;
using System.Text.Json;
using Jellyfin.Plugin.Subscriptions.Data;
using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Providers;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class WxPusherChannelSetupHandlerTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-08-10T00:00:00Z");

    [Fact]
    public async Task Pairing_CreatesCurrentUserChannelAndSendsSafeTest()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var repository = new SqliteNotificationChannelRepository(database);
        var protector = new Base64ChannelProtector();
        var integration = new StubIntegrationService();
        var apiClient = new PairingApiClient("UID_abcdefgh1234");
        var provider = new WxPusherNotificationProvider(integration, apiClient);
        var catalog = new NotificationProviderCatalog([provider]);
        var handler = new WxPusherChannelSetupHandler(
            integration,
            apiClient,
            repository,
            protector,
            catalog,
            new FixedTimeProvider(Now));

        var session = await handler.BeginAsync(
            TestData.UserId,
            new NotificationChannelSetupOptions("我的微信", "我的影院", PrivacyLevel.HighlyPrivate, true),
            CancellationToken.None);
        Assert.DoesNotContain(TestData.UserId.ToString("D"), apiClient.Extra, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(10, session.PollAfterSeconds);
        Assert.Null(await handler.PollAsync(Guid.NewGuid(), session.Id, CancellationToken.None));

        var result = await handler.PollAsync(TestData.UserId, session.Id, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("completed", result.Status);
        Assert.NotNull(result.ChannelId);
        Assert.Null(result.TestErrorCode);
        var channel = await repository.GetAsync(TestData.UserId, result.ChannelId!.Value, CancellationToken.None);
        Assert.NotNull(channel);
        Assert.Equal("wxpusher", channel.Provider);
        Assert.Equal("我的影院", channel.NotificationSourceName);
        Assert.Equal(PrivacyLevel.HighlyPrivate, channel.PrivacyLevel);
        Assert.True(channel.IsDefault);
        Assert.Equal("WxPusher ····1234", channel.ConfigHint);
        Assert.NotEqual("UID_abcdefgh1234", channel.ProtectedConfig);
        var config = JsonSerializer.Deserialize<Dictionary<string, string>>(
            protector.Unprotect(channel.ProtectedConfig));
        Assert.Equal("UID_abcdefgh1234", config!["uid"]);
        Assert.Equal("我的影院 通知", apiClient.Notification!.Title);
        Assert.Equal("Jellyfin SubNotify 测试成功。本消息不包含媒体信息。", apiClient.Notification!.Body);
        Assert.Equal(1, apiClient.SendCount);

        var repeated = await handler.PollAsync(TestData.UserId, session.Id, CancellationToken.None);
        Assert.Equal(result.ChannelId, repeated!.ChannelId);
        Assert.Equal(1, apiClient.SendCount);
    }

    [Fact]
    public async Task PendingPairing_EnforcesTenSecondServerPollInterval()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var repository = new SqliteNotificationChannelRepository(database);
        var integration = new StubIntegrationService();
        var apiClient = new PairingApiClient(null);
        var provider = new WxPusherNotificationProvider(integration, apiClient);
        var handler = new WxPusherChannelSetupHandler(
            integration,
            apiClient,
            repository,
            new Base64ChannelProtector(),
            new NotificationProviderCatalog([provider]),
            new FixedTimeProvider(Now));
        var session = await handler.BeginAsync(
            TestData.UserId,
            new NotificationChannelSetupOptions("微信", NotificationSource.DefaultName, PrivacyLevel.HighlyPrivate, false),
            CancellationToken.None);

        var first = await handler.PollAsync(TestData.UserId, session.Id, CancellationToken.None);
        var second = await handler.PollAsync(TestData.UserId, session.Id, CancellationToken.None);

        Assert.Equal("pending", first!.Status);
        Assert.Equal("pending", second!.Status);
        Assert.Equal(10, second.PollAfterSeconds);
        Assert.Equal(1, apiClient.QueryCount);
        Assert.True(await handler.CancelAsync(TestData.UserId, session.Id, CancellationToken.None));
        Assert.Null(await handler.PollAsync(TestData.UserId, session.Id, CancellationToken.None));
    }

    private sealed class StubIntegrationService : IWxPusherIntegrationService
    {
        public string Key => "wxpusher";

        public Task<WxPusherIntegrationStatus> GetStatusAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new WxPusherIntegrationStatus(true, true, "AT_····5678", Now));

        public Task<WxPusherIntegrationStatus> ConfigureAsync(string appToken, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> DeleteAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<string?> GetAppTokenAsync(CancellationToken cancellationToken) =>
            Task.FromResult<string?>("AT_abcdefgh12345678");

        public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => Task.FromResult(true);
    }

    private sealed class PairingApiClient(string? scannedUid) : IWxPusherApiClient
    {
        public string Extra { get; private set; } = string.Empty;

        public int QueryCount { get; private set; }

        public int SendCount { get; private set; }

        public ComposedNotification? Notification { get; private set; }

        public Task<WxPusherQrCode> CreateQrCodeAsync(
            string appToken,
            string extra,
            int validTimeSeconds,
            CancellationToken cancellationToken)
        {
            Extra = extra;
            return Task.FromResult(new WxPusherQrCode(
                "QR_code123",
                new Uri("https://wxpusher.zjiecode.com/api/qrcode/test.png")));
        }

        public Task<string?> QueryScannedUidAsync(string code, CancellationToken cancellationToken)
        {
            QueryCount++;
            return Task.FromResult(scannedUid);
        }

        public Task SendAsync(
            string appToken,
            string uid,
            ComposedNotification notification,
            CancellationToken cancellationToken)
        {
            SendCount++;
            Notification = notification;
            return Task.CompletedTask;
        }
    }

    private sealed class Base64ChannelProtector : IChannelConfigProtector
    {
        public string Protect(string plaintext) => Convert.ToBase64String(Encoding.UTF8.GetBytes(plaintext));

        public string Unprotect(string protectedValue) => Encoding.UTF8.GetString(Convert.FromBase64String(protectedValue));
    }

    private sealed class FixedTimeProvider(DateTimeOffset value) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => value;
    }
}
