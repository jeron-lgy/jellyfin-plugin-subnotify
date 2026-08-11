using System.Net;
using System.Net.Http.Json;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Providers;

/// <summary>Sends a provider-neutral JSON document to a user-configured HTTP webhook.</summary>
public sealed class GenericWebhookNotificationProvider : INotificationProvider
{
    private readonly IWebhookHttpSender _httpSender;

    /// <summary>Initializes the generic webhook provider.</summary>
    public GenericWebhookNotificationProvider(IWebhookHttpSender httpSender)
    {
        _httpSender = httpSender;
    }

    /// <inheritdoc />
    public string Key => "generic_webhook";

    /// <inheritdoc />
    public bool TryValidateConfiguration(
        IReadOnlyDictionary<string, string> configuration,
        out string? error)
    {
        if (!configuration.TryGetValue("url", out var rawUrl)
            || !Uri.TryCreate(rawUrl, UriKind.Absolute, out var endpoint)
            || (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps)
            || !string.IsNullOrEmpty(endpoint.UserInfo))
        {
            error = "Generic Webhook requires an absolute HTTP(S) URL without embedded credentials.";
            return false;
        }

        error = null;
        return true;
    }

    /// <inheritdoc />
    public string? CreateConfigHint(IReadOnlyDictionary<string, string> configuration) =>
        configuration.TryGetValue("url", out var rawUrl)
        && Uri.TryCreate(rawUrl, UriKind.Absolute, out var endpoint)
            ? endpoint.GetLeftPart(UriPartial.Authority)
            : null;

    /// <inheritdoc />
    public async Task SendAsync(
        ComposedNotification notification,
        IReadOnlyDictionary<string, string> protectedConfiguration,
        CancellationToken cancellationToken)
    {
        if (!protectedConfiguration.TryGetValue("url", out var rawUrl)
            || !Uri.TryCreate(rawUrl, UriKind.Absolute, out var endpoint)
            || (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps)
            || !string.IsNullOrEmpty(endpoint.UserInfo))
        {
            throw new NotificationProviderException("invalid_webhook_url", retryable: false);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(new
            {
                notification.Title,
                notification.Body,
                ImageUrl = notification.ImageUrl?.ToString(),
                ActionUrl = notification.ActionUrl?.ToString()
            })
        };
        if (protectedConfiguration.TryGetValue("authorization", out var authorization)
            && !string.IsNullOrWhiteSpace(authorization)
            && !request.Headers.TryAddWithoutValidation("Authorization", authorization))
        {
            throw new NotificationProviderException("invalid_authorization_header", retryable: false);
        }

        var response = await _httpSender.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var statusCode = response.StatusCode;
        if ((int)statusCode is >= 200 and <= 299)
        {
            return;
        }

        var retryable = statusCode is HttpStatusCode.RequestTimeout
            or HttpStatusCode.TooManyRequests
            || (int)statusCode >= 500;
        throw new NotificationProviderException(
            "webhook_http_" + (int)statusCode,
            retryable);
    }
}
