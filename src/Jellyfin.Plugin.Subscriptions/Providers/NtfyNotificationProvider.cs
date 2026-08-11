using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Providers;

/// <summary>Sends privacy-filtered notifications through a shared self-hosted ntfy publisher.</summary>
public sealed partial class NtfyNotificationProvider : INotificationProvider
{
    private readonly INtfyIntegrationService _integrationService;
    private readonly IWebhookHttpSender _httpSender;

    /// <summary>Initializes the provider.</summary>
    public NtfyNotificationProvider(
        INtfyIntegrationService integrationService,
        IWebhookHttpSender httpSender)
    {
        _integrationService = integrationService;
        _httpSender = httpSender;
    }

    /// <inheritdoc />
    public string Key => NtfyIntegrationService.ProviderKey;

    /// <inheritdoc />
    public bool TryValidateConfiguration(
        IReadOnlyDictionary<string, string> configuration,
        out string? error)
    {
        if (!TryReadChannelConfiguration(configuration, out _, out _))
        {
            error = "ntfy channels must be created by the topic provisioning flow.";
            return false;
        }

        error = null;
        return true;
    }

    /// <inheritdoc />
    public string? CreateConfigHint(IReadOnlyDictionary<string, string> configuration)
    {
        if (!TryReadChannelConfiguration(configuration, out var topic, out var baseUrl))
        {
            return null;
        }

        return $"{baseUrl.Host} · ntfy ····{topic[^6..]}";
    }

    /// <inheritdoc />
    public async Task SendAsync(
        ComposedNotification notification,
        IReadOnlyDictionary<string, string> protectedConfiguration,
        CancellationToken cancellationToken)
    {
        if (!TryReadChannelConfiguration(protectedConfiguration, out var topic, out var channelBaseUrl))
        {
            throw new NotificationProviderException("invalid_ntfy_channel", retryable: false);
        }

        var integration = await _integrationService.GetConfigurationAsync(cancellationToken).ConfigureAwait(false);
        if (integration is null)
        {
            throw new NotificationProviderException("ntfy_admin_not_configured", retryable: false);
        }

        if (!Uri.Compare(
                integration.BaseUrl,
                channelBaseUrl,
                UriComponents.SchemeAndServer,
                UriFormat.SafeUnescaped,
                StringComparison.OrdinalIgnoreCase).Equals(0))
        {
            throw new NotificationProviderException("ntfy_server_changed_reprovision_required", retryable: false);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, integration.BaseUrl)
        {
            Content = JsonContent.Create(new
            {
                topic,
                title = notification.Title,
                message = notification.Body,
                click = notification.ActionUrl?.AbsoluteUri,
                priority = 3,
                tags = new[] { "movie_camera" }
            })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", integration.AccessToken);

        WebhookHttpResponse response;
        try
        {
            response = await _httpSender.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (NotificationProviderException exception) when (exception.Code.StartsWith("webhook_", StringComparison.Ordinal))
        {
            throw new NotificationProviderException(
                "ntfy_" + exception.Code["webhook_".Length..],
                exception.Retryable,
                exception);
        }

        if ((int)response.StatusCode is < 200 or > 299)
        {
            throw new NotificationProviderException(
                "ntfy_http_" + ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture),
                IsRetryableHttpStatus(response.StatusCode));
        }

        try
        {
            using var document = JsonDocument.Parse(response.Body);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("topic", out var topicElement)
                || !string.Equals(topicElement.GetString(), topic, StringComparison.Ordinal))
            {
                throw new NotificationProviderException("ntfy_invalid_response", retryable: true);
            }
        }
        catch (JsonException exception)
        {
            throw new NotificationProviderException("ntfy_invalid_response", retryable: true, exception);
        }
    }

    internal static bool TryReadChannelConfiguration(
        IReadOnlyDictionary<string, string> configuration,
        out string topic,
        out Uri baseUrl)
    {
        topic = string.Empty;
        baseUrl = null!;
        if (!configuration.TryGetValue("topic", out var rawTopic)
            || !configuration.TryGetValue("baseUrl", out var rawBaseUrl)
            || !TopicRegex().IsMatch(rawTopic)
            || !NtfyIntegrationService.TryNormalizeBaseUrl(rawBaseUrl, out baseUrl))
        {
            return false;
        }

        topic = rawTopic;
        return true;
    }

    private static bool IsRetryableHttpStatus(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests
        || (int)statusCode >= 500;

    [GeneratedRegex(@"^jfs-[A-Za-z0-9_-]{32}$", RegexOptions.CultureInvariant)]
    private static partial Regex TopicRegex();
}
