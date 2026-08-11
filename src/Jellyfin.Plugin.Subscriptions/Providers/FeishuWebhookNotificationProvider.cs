using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Providers;

/// <summary>Sends text notifications through a Feishu custom-bot webhook.</summary>
public sealed class FeishuWebhookNotificationProvider : INotificationProvider
{
    private const string FeishuHost = "open.feishu.cn";
    private const string HookPathPrefix = "/open-apis/bot/v2/hook/";
    private readonly IWebhookHttpSender _httpSender;

    /// <summary>Initializes the Feishu webhook provider.</summary>
    public FeishuWebhookNotificationProvider(IWebhookHttpSender httpSender)
    {
        _httpSender = httpSender;
    }

    /// <inheritdoc />
    public string Key => "feishu_webhook";

    /// <inheritdoc />
    public bool TryValidateConfiguration(
        IReadOnlyDictionary<string, string> configuration,
        out string? error)
    {
        if (!configuration.TryGetValue("url", out var rawUrl)
            || !TryCreateEndpoint(rawUrl, out _))
        {
            error = "Feishu Webhook requires an official HTTPS custom-bot URL.";
            return false;
        }

        error = null;
        return true;
    }

    /// <inheritdoc />
    public string? CreateConfigHint(IReadOnlyDictionary<string, string> configuration) =>
        configuration.TryGetValue("url", out var rawUrl)
        && TryCreateEndpoint(rawUrl, out var endpoint)
            ? endpoint.GetLeftPart(UriPartial.Authority)
            : null;

    /// <inheritdoc />
    public async Task SendAsync(
        ComposedNotification notification,
        IReadOnlyDictionary<string, string> protectedConfiguration,
        CancellationToken cancellationToken)
    {
        if (!protectedConfiguration.TryGetValue("url", out var rawUrl)
            || !TryCreateEndpoint(rawUrl, out var endpoint))
        {
            throw new NotificationProviderException("invalid_feishu_webhook_url", retryable: false);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(new
            {
                msg_type = "text",
                content = new
                {
                    text = ComposeText(notification)
                }
            })
        };

        var response = await _httpSender.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if ((int)response.StatusCode is < 200 or > 299)
        {
            throw new NotificationProviderException(
                "feishu_http_" + (int)response.StatusCode,
                IsRetryableHttpStatus(response.StatusCode));
        }

        try
        {
            using var document = JsonDocument.Parse(response.Body);
            if (!TryGetBusinessCode(document.RootElement, out var code))
            {
                throw new NotificationProviderException("feishu_invalid_response", retryable: true);
            }

            if (code != 0)
            {
                throw new NotificationProviderException("feishu_code_" + code, retryable: false);
            }
        }
        catch (JsonException exception)
        {
            throw new NotificationProviderException("feishu_invalid_response", retryable: true, exception);
        }
    }

    internal static bool TryCreateEndpoint(string rawUrl, out Uri endpoint)
    {
        if (Uri.TryCreate(rawUrl, UriKind.Absolute, out var parsed)
            && parsed.Scheme == Uri.UriSchemeHttps
            && parsed.Host.Equals(FeishuHost, StringComparison.OrdinalIgnoreCase)
            && parsed.AbsolutePath.StartsWith(HookPathPrefix, StringComparison.Ordinal)
            && parsed.AbsolutePath.Length > HookPathPrefix.Length
            && string.IsNullOrEmpty(parsed.UserInfo)
            && string.IsNullOrEmpty(parsed.Query)
            && string.IsNullOrEmpty(parsed.Fragment))
        {
            endpoint = parsed;
            return true;
        }

        endpoint = null!;
        return false;
    }

    private static string ComposeText(ComposedNotification notification)
    {
        var text = $"{notification.Title}\n{notification.Body}";
        return notification.ActionUrl is null
            ? text
            : $"{text}\n查看详情：{notification.ActionUrl}";
    }

    private static bool TryGetBusinessCode(JsonElement root, out int code)
    {
        if (root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("code", out var codeElement)
            && codeElement.TryGetInt32(out code))
        {
            return true;
        }

        if (root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("StatusCode", out var legacyCode)
            && legacyCode.TryGetInt32(out code))
        {
            return true;
        }

        code = default;
        return false;
    }

    private static bool IsRetryableHttpStatus(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests
        || (int)statusCode >= 500;
}
