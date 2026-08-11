using System.Net;
using System.Text.Json;
using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Providers;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class WxPusherApiClientTests
{
    [Fact]
    public async Task SendAsync_UsesOfficialEndpointAndOneUidWithEscapedHtml()
    {
        var sender = new QueueSender(new WebhookHttpResponse(
            HttpStatusCode.OK,
            "{\"code\":1000,\"data\":[{\"code\":1000}]}"));
        var client = new WxPusherApiClient(sender, new NoopRateGate());

        await client.SendAsync(
            "AT_abcdefgh12345678",
            "UID_abcdefgh1234",
            new ComposedNotification(
                "Jellyfin <通知>",
                "内容 & 测试",
                null,
                new Uri("https://jellyfin.example/details/1")),
            CancellationToken.None);

        Assert.Equal(new Uri("https://wxpusher.zjiecode.com/api/send/message"), sender.RequestUri);
        Assert.Equal(HttpMethod.Post, sender.Method);
        using var document = JsonDocument.Parse(sender.Body);
        var root = document.RootElement;
        Assert.Equal("AT_abcdefgh12345678", root.GetProperty("appToken").GetString());
        Assert.Equal("UID_abcdefgh1234", root.GetProperty("uids")[0].GetString());
        Assert.Equal(2, root.GetProperty("contentType").GetInt32());
        Assert.Equal("https://jellyfin.example/details/1", root.GetProperty("url").GetString());
        Assert.Contains("&lt;通知&gt;", root.GetProperty("content").GetString(), StringComparison.Ordinal);
        Assert.Contains("内容 &amp; 测试", root.GetProperty("content").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PairingEndpoints_CreateQrAndReturnUidWithoutSendingSecretsElsewhere()
    {
        var sender = new QueueSender(
            new WebhookHttpResponse(
                HttpStatusCode.OK,
                "{\"code\":1000,\"data\":{\"code\":\"QR_code123\",\"url\":\"https://wxpusher.zjiecode.com/api/qrcode/test.png\"}}"),
            new WebhookHttpResponse(
                HttpStatusCode.OK,
                "{\"code\":1000,\"data\":{\"uid\":\"UID_abcdefgh1234\"}}"));
        var client = new WxPusherApiClient(sender, new NoopRateGate());

        var qr = await client.CreateQrCodeAsync(
            "AT_abcdefgh12345678",
            "opaque_extra_1234567890",
            600,
            CancellationToken.None);
        var uid = await client.QueryScannedUidAsync(qr.Code, CancellationToken.None);

        Assert.Equal("QR_code123", qr.Code);
        Assert.Equal("https://wxpusher.zjiecode.com/api/qrcode/test.png", qr.Url.AbsoluteUri);
        Assert.Equal("UID_abcdefgh1234", uid);
        Assert.Equal(
            new Uri("https://wxpusher.zjiecode.com/api/fun/scan-qrcode-uid?code=QR_code123"),
            sender.RequestUri);
        Assert.DoesNotContain("AT_abcdefgh12345678", sender.RequestUri!.AbsoluteUri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{\"code\":1001,\"msg\":\"secret response\"}", "wxpusher_code_1001")]
    [InlineData("{\"code\":1000,\"data\":[{\"code\":1002,\"msg\":\"secret response\"}]}", "wxpusher_recipient_code_1002")]
    public async Task SendAsync_UsesSafeBusinessCodes(string response, string expectedCode)
    {
        var client = new WxPusherApiClient(
            new QueueSender(new WebhookHttpResponse(HttpStatusCode.OK, response)),
            new NoopRateGate());

        var exception = await Assert.ThrowsAsync<NotificationProviderException>(() => client.SendAsync(
            "AT_abcdefgh12345678",
            "UID_abcdefgh1234",
            new ComposedNotification("Title", "Body", null, null),
            CancellationToken.None));

        Assert.Equal(expectedCode, exception.Code);
        Assert.DoesNotContain("secret response", exception.ToString(), StringComparison.Ordinal);
    }

    private sealed class NoopRateGate : IWxPusherRateGate
    {
        public Task WaitAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class QueueSender(params WebhookHttpResponse[] responses) : IWebhookHttpSender
    {
        private readonly Queue<WebhookHttpResponse> _responses = new(responses);

        public HttpMethod? Method { get; private set; }

        public Uri? RequestUri { get; private set; }

        public string Body { get; private set; } = string.Empty;

        public async Task<WebhookHttpResponse> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Method = request.Method;
            RequestUri = request.RequestUri;
            Body = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return _responses.Dequeue();
        }
    }
}
