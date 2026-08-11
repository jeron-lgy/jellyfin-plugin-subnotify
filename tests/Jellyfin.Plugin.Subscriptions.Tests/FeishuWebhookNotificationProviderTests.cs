using System.Net;
using System.Text.Json;
using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Providers;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class FeishuWebhookNotificationProviderTests
{
    private const string ValidUrl = "https://open.feishu.cn/open-apis/bot/v2/hook/00000000-0000-0000-0000-000000000000";

    [Fact]
    public async Task SendAsync_PostsFeishuTextPayloadAndAcceptsZeroBusinessCode()
    {
        var sender = new CapturingSender(HttpStatusCode.OK, "{\"code\":0,\"msg\":\"success\"}");
        var provider = new FeishuWebhookNotificationProvider(sender);

        await provider.SendAsync(
            new ComposedNotification(
                "Jellyfin 通知",
                "新内容已加入",
                null,
                new Uri("https://jellyfin.example/details/1")),
            new Dictionary<string, string> { ["url"] = ValidUrl },
            CancellationToken.None);

        Assert.Equal(HttpMethod.Post, sender.Method);
        Assert.Equal(new Uri(ValidUrl), sender.Uri);
        Assert.Contains("\"msg_type\":\"text\"", sender.Body, StringComparison.Ordinal);
        Assert.Contains("\"content\":{\"text\":", sender.Body, StringComparison.Ordinal);
        using var document = JsonDocument.Parse(sender.Body);
        var text = document.RootElement.GetProperty("content").GetProperty("text").GetString();
        Assert.Contains("Jellyfin 通知\n新内容已加入", text, StringComparison.Ordinal);
        Assert.Contains("查看详情", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SendAsync_AcceptsLegacyZeroStatusCode()
    {
        var provider = new FeishuWebhookNotificationProvider(
            new CapturingSender(HttpStatusCode.OK, "{\"StatusCode\":0,\"StatusMessage\":\"success\"}"));

        await provider.SendAsync(
            new ComposedNotification("Title", "Body", null, null),
            new Dictionary<string, string> { ["url"] = ValidUrl },
            CancellationToken.None);
    }

    [Theory]
    [InlineData("https://example.com/open-apis/bot/v2/hook/token")]
    [InlineData("http://open.feishu.cn/open-apis/bot/v2/hook/token")]
    [InlineData("https://open.feishu.cn/open-apis/bot/v2/hook/")]
    [InlineData("https://open.feishu.cn/open-apis/bot/v2/hook/token?secret=leak")]
    public async Task SendAsync_RejectsNonOfficialOrMalformedEndpoint(string url)
    {
        var provider = new FeishuWebhookNotificationProvider(
            new CapturingSender(HttpStatusCode.OK, "{\"code\":0}"));

        var exception = await Assert.ThrowsAsync<NotificationProviderException>(() => provider.SendAsync(
            new ComposedNotification("Title", "Body", null, null),
            new Dictionary<string, string> { ["url"] = url },
            CancellationToken.None));

        Assert.Equal("invalid_feishu_webhook_url", exception.Code);
        Assert.False(exception.Retryable);
    }

    [Fact]
    public async Task SendAsync_RejectsNonzeroBusinessCodeWithoutExposingMessage()
    {
        var provider = new FeishuWebhookNotificationProvider(
            new CapturingSender(HttpStatusCode.OK, "{\"code\":9499,\"msg\":\"secret response\"}"));

        var exception = await Assert.ThrowsAsync<NotificationProviderException>(() => provider.SendAsync(
            new ComposedNotification("Title", "Body", null, null),
            new Dictionary<string, string> { ["url"] = ValidUrl },
            CancellationToken.None));

        Assert.Equal("feishu_code_9499", exception.Code);
        Assert.DoesNotContain("secret response", exception.ToString(), StringComparison.Ordinal);
        Assert.False(exception.Retryable);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, false)]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, true)]
    public async Task SendAsync_ClassifiesHttpStatus(HttpStatusCode statusCode, bool retryable)
    {
        var provider = new FeishuWebhookNotificationProvider(
            new CapturingSender(statusCode, string.Empty));

        var exception = await Assert.ThrowsAsync<NotificationProviderException>(() => provider.SendAsync(
            new ComposedNotification("Title", "Body", null, null),
            new Dictionary<string, string> { ["url"] = ValidUrl },
            CancellationToken.None));

        Assert.Equal("feishu_http_" + (int)statusCode, exception.Code);
        Assert.Equal(retryable, exception.Retryable);
    }

    [Fact]
    public async Task SendAsync_RejectsInvalidSuccessResponse()
    {
        var provider = new FeishuWebhookNotificationProvider(
            new CapturingSender(HttpStatusCode.OK, "not-json"));

        var exception = await Assert.ThrowsAsync<NotificationProviderException>(() => provider.SendAsync(
            new ComposedNotification("Title", "Body", null, null),
            new Dictionary<string, string> { ["url"] = ValidUrl },
            CancellationToken.None));

        Assert.Equal("feishu_invalid_response", exception.Code);
        Assert.True(exception.Retryable);
    }

    private sealed class CapturingSender(HttpStatusCode statusCode, string responseBody) : IWebhookHttpSender
    {
        public HttpMethod? Method { get; private set; }

        public Uri? Uri { get; private set; }

        public string Body { get; private set; } = string.Empty;

        public async Task<WebhookHttpResponse> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Method = request.Method;
            Uri = request.RequestUri;
            Body = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return new WebhookHttpResponse(statusCode, responseBody);
        }
    }
}
