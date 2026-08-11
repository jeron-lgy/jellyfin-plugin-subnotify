using System.Text;
using System.Text.Json;
using Jellyfin.Plugin.Subscriptions.Data;
using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Providers;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class NtfyChannelProvisioningServiceTests
{
    private const string Token = "tk_abcdefghijklmnopqrstuvwxyz123";
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-08-10T00:00:00Z");

    [Fact]
    public async Task Provision_CreatesEncryptedRandomCapabilityOwnedByCurrentUser()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var repository = new SqliteNotificationChannelRepository(database);
        var protector = new Base64ChannelProtector();
        var integration = new StubIntegrationService();
        var provider = new NtfyNotificationProvider(integration, new UnusedSender());
        var service = new NtfyChannelProvisioningService(
            integration,
            repository,
            protector,
            new NotificationProviderCatalog([provider]),
            new FixedTimeProvider(Now));

        var result = await service.ProvisionAsync(
            TestData.UserId,
            new NotificationChannelSetupOptions("我的 ntfy", "我的影院", PrivacyLevel.HighlyPrivate, true),
            CancellationToken.None);

        Assert.StartsWith("jfs-", result.Topic, StringComparison.Ordinal);
        Assert.Equal(36, result.Topic.Length);
        Assert.Equal("https://push.example.com", result.ServerUrl);
        Assert.StartsWith("ntfy://push.example.com/", result.AndroidDeepLink, StringComparison.Ordinal);
        Assert.Equal($"https://push.example.com/{result.Topic}", result.WebTopicUrl);
        Assert.Equal("https://push.example.com/download/ntfy-android.apk", result.AndroidDownloadUrl);
        Assert.Equal(NtfyIntegrationService.DefaultIosDownloadUrl, result.IosDownloadUrl);
        Assert.False(result.RequiresReprovisioning);
        var channel = await repository.GetAsync(TestData.UserId, result.ChannelId, CancellationToken.None);
        Assert.NotNull(channel);
        Assert.Equal("ntfy", channel.Provider);
        Assert.Equal("我的影院", channel.NotificationSourceName);
        Assert.Equal(PrivacyLevel.HighlyPrivate, channel.PrivacyLevel);
        Assert.True(channel.IsDefault);
        Assert.DoesNotContain(result.Topic, channel.ProtectedConfig, StringComparison.Ordinal);
        var values = JsonSerializer.Deserialize<Dictionary<string, string>>(
            protector.Unprotect(channel.ProtectedConfig));
        Assert.Equal(result.Topic, values!["topic"]);
        Assert.Equal("https://push.example.com/", values["baseUrl"]);
        Assert.Null(await service.GetAsync(Guid.NewGuid(), result.ChannelId, CancellationToken.None));
    }

    [Fact]
    public async Task Get_FlagsExistingChannelWhenAdministratorChangesServer()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var repository = new SqliteNotificationChannelRepository(database);
        var protector = new Base64ChannelProtector();
        var initialIntegration = new StubIntegrationService();
        var provider = new NtfyNotificationProvider(initialIntegration, new UnusedSender());
        var catalog = new NotificationProviderCatalog([provider]);
        var initialService = new NtfyChannelProvisioningService(
            initialIntegration,
            repository,
            protector,
            catalog,
            new FixedTimeProvider(Now));
        var created = await initialService.ProvisionAsync(
            TestData.UserId,
            new NotificationChannelSetupOptions("ntfy", NotificationSource.DefaultName, PrivacyLevel.HighlyPrivate, false),
            CancellationToken.None);
        var changedService = new NtfyChannelProvisioningService(
            new StubIntegrationService(new Uri("https://new-push.example.com/")),
            repository,
            protector,
            catalog,
            new FixedTimeProvider(Now));

        var result = await changedService.GetAsync(TestData.UserId, created.ChannelId, CancellationToken.None);

        Assert.NotNull(result);
        Assert.True(result.RequiresReprovisioning);
        Assert.Equal("https://push.example.com", result.ServerUrl);
    }

    private sealed class StubIntegrationService(Uri? baseUrl = null) : INtfyIntegrationService
    {
        public string Key => "ntfy";

        public Task<NtfyIntegrationStatus> GetStatusAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new NtfyIntegrationStatus(true, true, BaseUrl.AbsoluteUri, "hint", Now));

        public Task<NtfyIntegrationStatus> ConfigureAsync(
            string baseUrl,
            string accessToken,
            string? androidDownloadUrl,
            string? iosDownloadUrl,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> DeleteAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<NtfyConnectionConfiguration?> GetConfigurationAsync(CancellationToken cancellationToken) =>
            Task.FromResult<NtfyConnectionConfiguration?>(new NtfyConnectionConfiguration(
                BaseUrl,
                Token,
                NtfyIntegrationService.CreateDefaultAndroidDownloadUrl(BaseUrl),
                new Uri(NtfyIntegrationService.DefaultIosDownloadUrl)));

        public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => Task.FromResult(true);

        private Uri BaseUrl { get; } = baseUrl ?? new Uri("https://push.example.com/");
    }

    private sealed class Base64ChannelProtector : IChannelConfigProtector
    {
        public string Protect(string plaintext) => Convert.ToBase64String(Encoding.UTF8.GetBytes(plaintext));

        public string Unprotect(string protectedValue) => Encoding.UTF8.GetString(Convert.FromBase64String(protectedValue));
    }

    private sealed class UnusedSender : IWebhookHttpSender
    {
        public Task<WebhookHttpResponse> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FixedTimeProvider(DateTimeOffset value) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => value;
    }
}
