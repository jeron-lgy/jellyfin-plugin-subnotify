using System.Net;
using System.Text.Json;
using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Providers;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class PushPlusNotificationProviderTests
{
    [Fact]
    public async Task SendAsync_PostsMarkdownPayloadAndAcceptsCode200()
    {
        var sender = new CapturingSender(HttpStatusCode.OK, "{\"code\":200,\"msg\":\"请求成功\",\"data\":\"123\"}");
        var provider = new PushPlusNotificationProvider(sender);

        await provider.SendAsync(
            new ComposedNotification(
                "Jellyfin 通知",
                "有新的订阅内容",
                null,
                new Uri("https://jellyfin.example/details/1")),
            new Dictionary<string, string> { ["token"] = "0123456789abcdef0123456789abcdef" },
            CancellationToken.None);

        Assert.Equal(HttpMethod.Post, sender.Method);
        Assert.Equal(new Uri("https://www.pushplus.plus/send/"), sender.Uri);
        using var document = JsonDocument.Parse(sender.Body);
        Assert.Equal("0123456789abcdef0123456789abcdef", document.RootElement.GetProperty("token").GetString());
        Assert.Equal("markdown", document.RootElement.GetProperty("template").GetString());
        Assert.Contains("查看详情", document.RootElement.GetProperty("content").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SendAsync_RejectsBusinessFailureWithoutResponseMessage()
    {
        var provider = new PushPlusNotificationProvider(
            new CapturingSender(HttpStatusCode.OK, "{\"code\":903,\"msg\":\"secret response\"}"));

        var exception = await Assert.ThrowsAsync<NotificationProviderException>(() => provider.SendAsync(
            new ComposedNotification("Title", "Body", null, null),
            new Dictionary<string, string> { ["token"] = "0123456789abcdef0123456789abcdef" },
            CancellationToken.None));

        Assert.Equal("pushplus_code_903", exception.Code);
        Assert.False(exception.Retryable);
        Assert.DoesNotContain("secret response", exception.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("token with spaces")]
    [InlineData("https://example.com/token")]
    public void Validate_RejectsMalformedToken(string token)
    {
        var provider = new PushPlusNotificationProvider(new CapturingSender(HttpStatusCode.OK, "{\"code\":200}"));

        Assert.False(provider.TryValidateConfiguration(
            new Dictionary<string, string> { ["token"] = token },
            out _));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, false)]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, true)]
    public async Task SendAsync_ClassifiesHttpStatus(HttpStatusCode statusCode, bool retryable)
    {
        var provider = new PushPlusNotificationProvider(new CapturingSender(statusCode, string.Empty));

        var exception = await Assert.ThrowsAsync<NotificationProviderException>(() => provider.SendAsync(
            new ComposedNotification("Title", "Body", null, null),
            new Dictionary<string, string> { ["token"] = "0123456789abcdef0123456789abcdef" },
            CancellationToken.None));

        Assert.Equal("pushplus_http_" + (int)statusCode, exception.Code);
        Assert.Equal(retryable, exception.Retryable);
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
