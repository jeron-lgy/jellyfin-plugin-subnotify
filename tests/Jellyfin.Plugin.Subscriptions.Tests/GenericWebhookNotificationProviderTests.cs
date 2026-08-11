using System.Net;
using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Providers;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class GenericWebhookNotificationProviderTests
{
    [Fact]
    public async Task SendAsync_PostsExpectedJsonAndAuthorizationHeader()
    {
        var sender = new CapturingSender(HttpStatusCode.NoContent);
        var provider = new GenericWebhookNotificationProvider(sender);
        var notification = new ComposedNotification("Title", "Body", null, null);

        await provider.SendAsync(
            notification,
            new Dictionary<string, string>
            {
                ["url"] = "https://example.invalid/hook",
                ["authorization"] = "Bearer secret-value"
            },
            CancellationToken.None);

        Assert.Equal(HttpMethod.Post, sender.Method);
        Assert.Equal(new Uri("https://example.invalid/hook"), sender.Uri);
        Assert.Equal("Bearer secret-value", sender.Authorization);
        Assert.Contains("\"title\":\"Title\"", sender.Body, StringComparison.Ordinal);
        Assert.Contains("\"body\":\"Body\"", sender.Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, false)]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, true)]
    public async Task SendAsync_ClassifiesHttpStatus(HttpStatusCode statusCode, bool retryable)
    {
        var provider = new GenericWebhookNotificationProvider(new CapturingSender(statusCode));

        var exception = await Assert.ThrowsAsync<NotificationProviderException>(() => provider.SendAsync(
            new ComposedNotification("Title", "Body", null, null),
            new Dictionary<string, string> { ["url"] = "https://example.invalid/hook" },
            CancellationToken.None));

        Assert.Equal(retryable, exception.Retryable);
        Assert.Equal("webhook_http_" + (int)statusCode, exception.Code);
    }

    private sealed class CapturingSender(HttpStatusCode statusCode) : IWebhookHttpSender
    {
        public HttpMethod? Method { get; private set; }

        public Uri? Uri { get; private set; }

        public string? Authorization { get; private set; }

        public string Body { get; private set; } = string.Empty;

        public async Task<WebhookHttpResponse> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Method = request.Method;
            Uri = request.RequestUri;
            Authorization = request.Headers.TryGetValues("Authorization", out var values)
                ? values.SingleOrDefault()
                : null;
            Body = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return new WebhookHttpResponse(statusCode, string.Empty);
        }
    }
}
