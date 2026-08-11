namespace Jellyfin.Plugin.Subscriptions.Providers;

/// <summary>A bounded webhook response safe for provider-specific status parsing.</summary>
public sealed record WebhookHttpResponse(System.Net.HttpStatusCode StatusCode, string Body);

/// <summary>Sends webhook requests through the plugin's SSRF-resistant network boundary.</summary>
public interface IWebhookHttpSender
{
    /// <summary>Sends a request and returns bounded response data after applying endpoint and transport restrictions.</summary>
    Task<WebhookHttpResponse> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken);
}
