using System.Net;
using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Providers;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class ServerChanNotificationProviderTests
{
    [Theory]
    [InlineData("SCTabcdefgh12345678", "https://sctapi.ftqq.com/SCTabcdefgh12345678.send")]
    [InlineData("sctp123tabcdefgh12345678", "https://123.push.ft07.com/send/sctp123tabcdefgh12345678.send")]
    public async Task SendAsync_UsesEndpointSelectedFromValidatedSendKey(string sendKey, string expectedUrl)
    {
        var sender = new CapturingSender(HttpStatusCode.OK, "{\"code\":0,\"message\":\"SUCCESS\"}");
        var provider = new ServerChanNotificationProvider(sender);

        await provider.SendAsync(
            new ComposedNotification(
                "Jellyfin 通知",
                "有新的订阅内容",
                null,
                new Uri("https://jellyfin.example/details/1")),
            new Dictionary<string, string> { ["sendKey"] = sendKey },
            CancellationToken.None);

        Assert.Equal(HttpMethod.Post, sender.Method);
        Assert.Equal(new Uri(expectedUrl), sender.Uri);
        Assert.Contains("title=Jellyfin+%E9%80%9A%E7%9F%A5", sender.Body, StringComparison.Ordinal);
        Assert.Contains("desp=", sender.Body, StringComparison.Ordinal);
        Assert.Contains("%E6%9F%A5%E7%9C%8B%E8%AF%A6%E6%83%85", sender.Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(9499, "serverchan_code_9499")]
    [InlineData(-1, "serverchan_code_-1")]
    public async Task SendAsync_RejectsBusinessFailureWithoutResponseMessage(int code, string expectedCode)
    {
        var provider = new ServerChanNotificationProvider(
            new CapturingSender(HttpStatusCode.OK, $"{{\"code\":{code},\"message\":\"secret response\"}}"));

        var exception = await Assert.ThrowsAsync<NotificationProviderException>(() => provider.SendAsync(
            new ComposedNotification("Title", "Body", null, null),
            new Dictionary<string, string> { ["sendKey"] = "SCTabcdefgh12345678" },
            CancellationToken.None));

        Assert.Equal(expectedCode, exception.Code);
        Assert.False(exception.Retryable);
        Assert.DoesNotContain("secret response", exception.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("SCTshort")]
    [InlineData("sctpABCtabcdefgh12345678")]
    [InlineData("https://example.com/key")]
    [InlineData("SCTabcd/../../internal")]
    public void Validate_RejectsMalformedSendKey(string sendKey)
    {
        var provider = new ServerChanNotificationProvider(new CapturingSender(HttpStatusCode.OK, "{\"code\":0}"));

        Assert.False(provider.TryValidateConfiguration(
            new Dictionary<string, string> { ["sendKey"] = sendKey },
            out _));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, false)]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, true)]
    public async Task SendAsync_ClassifiesHttpStatus(HttpStatusCode statusCode, bool retryable)
    {
        var provider = new ServerChanNotificationProvider(new CapturingSender(statusCode, string.Empty));

        var exception = await Assert.ThrowsAsync<NotificationProviderException>(() => provider.SendAsync(
            new ComposedNotification("Title", "Body", null, null),
            new Dictionary<string, string> { ["sendKey"] = "SCTabcdefgh12345678" },
            CancellationToken.None));

        Assert.Equal("serverchan_http_" + (int)statusCode, exception.Code);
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
