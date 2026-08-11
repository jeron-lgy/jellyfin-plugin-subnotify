using System.Net;
using System.Text.Json;
using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Providers;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class NtfyNotificationProviderTests
{
    private const string Token = "tk_abcdefghijklmnopqrstuvwxyz123";
    private const string Topic = "jfs-abcdefghijklmnopqrstuvwxyzABCDEF";

    [Fact]
    public async Task SendAsync_PostsAuthenticatedJsonToConfiguredServer()
    {
        var sender = new CapturingSender(HttpStatusCode.OK, $"{{\"id\":\"message1\",\"topic\":\"{Topic}\"}}");
        var provider = new NtfyNotificationProvider(new StubIntegrationService(), sender);

        await provider.SendAsync(
            new ComposedNotification(
                "Jellyfin 通知",
                "有新的订阅内容",
                null,
                new Uri("https://jellyfin.example/web/#/details?id=1")),
            ChannelConfiguration(),
            CancellationToken.None);

        Assert.Equal(HttpMethod.Post, sender.Method);
        Assert.Equal(new Uri("https://push.example.com/"), sender.Uri);
        Assert.Equal("Bearer", sender.AuthorizationScheme);
        Assert.Equal(Token, sender.AuthorizationParameter);
        using var document = JsonDocument.Parse(sender.Body);
        Assert.Equal(Topic, document.RootElement.GetProperty("topic").GetString());
        Assert.Equal("Jellyfin 通知", document.RootElement.GetProperty("title").GetString());
        Assert.Equal("有新的订阅内容", document.RootElement.GetProperty("message").GetString());
        Assert.Equal("https://jellyfin.example/web/#/details?id=1", document.RootElement.GetProperty("click").GetString());
    }

    [Fact]
    public async Task SendAsync_RequiresReprovisioningAfterServerOriginChanges()
    {
        var provider = new NtfyNotificationProvider(
            new StubIntegrationService(new Uri("https://new-push.example.com/")),
            new CapturingSender(HttpStatusCode.OK, string.Empty));

        var exception = await Assert.ThrowsAsync<NotificationProviderException>(() => provider.SendAsync(
            new ComposedNotification("Title", "Body", null, null),
            ChannelConfiguration(),
            CancellationToken.None));

        Assert.Equal("ntfy_server_changed_reprovision_required", exception.Code);
        Assert.False(exception.Retryable);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, false)]
    [InlineData(HttpStatusCode.Forbidden, false)]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, true)]
    public async Task SendAsync_ClassifiesHttpStatus(HttpStatusCode statusCode, bool retryable)
    {
        var provider = new NtfyNotificationProvider(
            new StubIntegrationService(),
            new CapturingSender(statusCode, string.Empty));

        var exception = await Assert.ThrowsAsync<NotificationProviderException>(() => provider.SendAsync(
            new ComposedNotification("Title", "Body", null, null),
            ChannelConfiguration(),
            CancellationToken.None));

        Assert.Equal("ntfy_http_" + (int)statusCode, exception.Code);
        Assert.Equal(retryable, exception.Retryable);
    }

    [Fact]
    public void Validate_RejectsUserSuppliedOrMalformedTopics()
    {
        var provider = new NtfyNotificationProvider(
            new StubIntegrationService(),
            new CapturingSender(HttpStatusCode.OK, string.Empty));

        Assert.False(provider.TryValidateConfiguration(
            new Dictionary<string, string>
            {
                ["topic"] = "jfs-short",
                ["baseUrl"] = "https://push.example.com/"
            },
            out _));
    }

    private static Dictionary<string, string> ChannelConfiguration() => new()
    {
        ["topic"] = Topic,
        ["baseUrl"] = "https://push.example.com/"
    };

    private sealed class StubIntegrationService(Uri? baseUrl = null) : INtfyIntegrationService
    {
        public string Key => "ntfy";

        public Task<NtfyIntegrationStatus> GetStatusAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new NtfyIntegrationStatus(true, true, BaseUrl.AbsoluteUri, "hint", DateTimeOffset.UtcNow));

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

    private sealed class CapturingSender(HttpStatusCode statusCode, string responseBody) : IWebhookHttpSender
    {
        public HttpMethod? Method { get; private set; }

        public Uri? Uri { get; private set; }

        public string? AuthorizationScheme { get; private set; }

        public string? AuthorizationParameter { get; private set; }

        public string Body { get; private set; } = string.Empty;

        public async Task<WebhookHttpResponse> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Method = request.Method;
            Uri = request.RequestUri;
            AuthorizationScheme = request.Headers.Authorization?.Scheme;
            AuthorizationParameter = request.Headers.Authorization?.Parameter;
            Body = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return new WebhookHttpResponse(statusCode, responseBody);
        }
    }
}
