using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Providers;

/// <summary>Sends privacy-filtered notifications through a user's PushPlus token.</summary>
public sealed partial class PushPlusNotificationProvider : INotificationProvider
{
    private static readonly Uri Endpoint = new("https://www.pushplus.plus/send/", UriKind.Absolute);
    private readonly IWebhookHttpSender _httpSender;

    /// <summary>Initializes the PushPlus provider.</summary>
    public PushPlusNotificationProvider(IWebhookHttpSender httpSender)
    {
        _httpSender = httpSender;
    }

    /// <inheritdoc />
    public string Key => "pushplus";

    /// <inheritdoc />
    public bool TryValidateConfiguration(
        IReadOnlyDictionary<string, string> configuration,
        out string? error)
    {
        if (!configuration.TryGetValue("token", out var token)
            || string.IsNullOrWhiteSpace(token)
            || !TokenRegex().IsMatch(token.Trim()))
        {
            error = "PushPlus requires a valid user token or message token.";
            return false;
        }

        error = null;
        return true;
    }

    /// <inheritdoc />
    public string? CreateConfigHint(IReadOnlyDictionary<string, string> configuration)
    {
        if (!configuration.TryGetValue("token", out var token)
            || string.IsNullOrWhiteSpace(token)
            || !TokenRegex().IsMatch(token.Trim()))
        {
            return null;
        }

        token = token.Trim();
        return "PushPlus ····" + token[^Math.Min(4, token.Length)..];
    }

    /// <inheritdoc />
    public async Task SendAsync(
        ComposedNotification notification,
        IReadOnlyDictionary<string, string> protectedConfiguration,
        CancellationToken cancellationToken)
    {
        if (!protectedConfiguration.TryGetValue("token", out var rawToken)
            || string.IsNullOrWhiteSpace(rawToken)
            || !TokenRegex().IsMatch(rawToken.Trim()))
        {
            throw new NotificationProviderException("invalid_pushplus_token", retryable: false);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = JsonContent.Create(new
            {
                token = rawToken.Trim(),
                title = notification.Title,
                content = ComposeBody(notification),
                template = "markdown"
            })
        };

        var response = await _httpSender.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if ((int)response.StatusCode is < 200 or > 299)
        {
            throw new NotificationProviderException(
                "pushplus_http_" + (int)response.StatusCode,
                IsRetryableHttpStatus(response.StatusCode));
        }

        try
        {
            using var document = JsonDocument.Parse(response.Body);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("code", out var codeElement)
                || !codeElement.TryGetInt32(out var code))
            {
                throw new NotificationProviderException("pushplus_invalid_response", retryable: true);
            }

            if (code != 200)
            {
                throw new NotificationProviderException(
                    "pushplus_code_" + code.ToString(CultureInfo.InvariantCulture),
                    retryable: false);
            }
        }
        catch (JsonException exception)
        {
            throw new NotificationProviderException("pushplus_invalid_response", retryable: true, exception);
        }
    }

    private static string ComposeBody(ComposedNotification notification) => notification.ActionUrl is null
        ? notification.Body
        : $"{notification.Body}\n\n[查看详情]({notification.ActionUrl})";

    private static bool IsRetryableHttpStatus(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests
        || (int)statusCode >= 500;

    [GeneratedRegex(@"^[A-Za-z0-9_-]{8,256}$", RegexOptions.CultureInvariant)]
    private static partial Regex TokenRegex();
}
