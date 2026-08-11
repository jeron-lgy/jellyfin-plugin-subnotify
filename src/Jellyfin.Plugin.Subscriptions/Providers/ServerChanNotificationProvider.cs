using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Providers;

/// <summary>Sends privacy-filtered notifications through Server酱 Turbo or Server酱³.</summary>
public sealed partial class ServerChanNotificationProvider : INotificationProvider
{
    private const string TurboHost = "sctapi.ftqq.com";
    private const string Sc3HostSuffix = ".push.ft07.com";
    private readonly IWebhookHttpSender _httpSender;

    /// <summary>Initializes the Server酱 provider.</summary>
    public ServerChanNotificationProvider(IWebhookHttpSender httpSender)
    {
        _httpSender = httpSender;
    }

    /// <inheritdoc />
    public string Key => "serverchan";

    /// <inheritdoc />
    public bool TryValidateConfiguration(
        IReadOnlyDictionary<string, string> configuration,
        out string? error)
    {
        if (!configuration.TryGetValue("sendKey", out var sendKey)
            || string.IsNullOrWhiteSpace(sendKey)
            || !TryCreateEndpoint(sendKey, out _))
        {
            error = "Server酱 requires a valid SCT or sctp SendKey.";
            return false;
        }

        error = null;
        return true;
    }

    /// <inheritdoc />
    public string? CreateConfigHint(IReadOnlyDictionary<string, string> configuration)
    {
        if (!configuration.TryGetValue("sendKey", out var sendKey)
            || string.IsNullOrWhiteSpace(sendKey)
            || !TryCreateEndpoint(sendKey, out _))
        {
            return null;
        }

        sendKey = sendKey.Trim();
        var variant = sendKey.StartsWith("sctp", StringComparison.Ordinal) ? "Server酱³" : "Server酱 Turbo";
        return variant + " ····" + sendKey[^Math.Min(4, sendKey.Length)..];
    }

    /// <inheritdoc />
    public async Task SendAsync(
        ComposedNotification notification,
        IReadOnlyDictionary<string, string> protectedConfiguration,
        CancellationToken cancellationToken)
    {
        if (!protectedConfiguration.TryGetValue("sendKey", out var sendKey)
            || string.IsNullOrWhiteSpace(sendKey)
            || !TryCreateEndpoint(sendKey, out var endpoint))
        {
            throw new NotificationProviderException("invalid_serverchan_sendkey", retryable: false);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["title"] = CreateTitle(notification.Title),
                ["desp"] = ComposeBody(notification)
            })
        };

        var response = await _httpSender.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if ((int)response.StatusCode is < 200 or > 299)
        {
            throw new NotificationProviderException(
                "serverchan_http_" + (int)response.StatusCode,
                IsRetryableHttpStatus(response.StatusCode));
        }

        try
        {
            using var document = JsonDocument.Parse(response.Body);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("code", out var codeElement)
                || !codeElement.TryGetInt32(out var code))
            {
                throw new NotificationProviderException("serverchan_invalid_response", retryable: true);
            }

            if (code != 0)
            {
                throw new NotificationProviderException(
                    "serverchan_code_" + code.ToString(CultureInfo.InvariantCulture),
                    retryable: false);
            }
        }
        catch (JsonException exception)
        {
            throw new NotificationProviderException("serverchan_invalid_response", retryable: true, exception);
        }
    }

    internal static bool TryCreateEndpoint(string rawSendKey, out Uri endpoint)
    {
        if (string.IsNullOrWhiteSpace(rawSendKey))
        {
            endpoint = null!;
            return false;
        }

        var sendKey = rawSendKey.Trim();
        if (TurboSendKeyRegex().IsMatch(sendKey))
        {
            endpoint = new Uri($"https://{TurboHost}/{sendKey}.send", UriKind.Absolute);
            return true;
        }

        var match = Sc3SendKeyRegex().Match(sendKey);
        if (match.Success)
        {
            var userId = match.Groups["uid"].Value;
            endpoint = new Uri($"https://{userId}{Sc3HostSuffix}/send/{sendKey}.send", UriKind.Absolute);
            return true;
        }

        endpoint = null!;
        return false;
    }

    private static string CreateTitle(string value)
    {
        var normalized = value.Replace('\r', ' ').Replace('\n', ' ').Trim();
        var info = new StringInfo(normalized);
        return info.LengthInTextElements <= 32
            ? normalized
            : info.SubstringByTextElements(0, 32);
    }

    private static string ComposeBody(ComposedNotification notification) => notification.ActionUrl is null
        ? notification.Body
        : $"{notification.Body}\n\n[查看详情]({notification.ActionUrl})";

    private static bool IsRetryableHttpStatus(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests
        || (int)statusCode >= 500;

    [GeneratedRegex(@"^SCT[A-Za-z0-9_-]{8,256}$", RegexOptions.CultureInvariant)]
    private static partial Regex TurboSendKeyRegex();

    [GeneratedRegex(@"^sctp(?<uid>[0-9]{1,20})t[A-Za-z0-9_-]{8,256}$", RegexOptions.CultureInvariant)]
    private static partial Regex Sc3SendKeyRegex();
}
