using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Providers;

/// <summary>Creates WxPusher pairing QR codes, polls scan results and sends messages.</summary>
public interface IWxPusherApiClient
{
    /// <summary>Creates one parameter QR code for a standard application.</summary>
    Task<WxPusherQrCode> CreateQrCodeAsync(
        string appToken,
        string extra,
        int validTimeSeconds,
        CancellationToken cancellationToken);

    /// <summary>Gets the UID that scanned a QR code, or null while it is pending.</summary>
    Task<string?> QueryScannedUidAsync(string code, CancellationToken cancellationToken);

    /// <summary>Sends one privacy-filtered notification to one UID.</summary>
    Task SendAsync(
        string appToken,
        string uid,
        ComposedNotification notification,
        CancellationToken cancellationToken);
}

/// <summary>A nonsecret parameter QR code result.</summary>
public sealed record WxPusherQrCode(string Code, Uri Url);

/// <summary>SSRF-resistant WxPusher HTTP client.</summary>
public sealed partial class WxPusherApiClient : IWxPusherApiClient
{
    private static readonly Uri CreateQrCodeEndpoint = new(
        "https://wxpusher.zjiecode.com/api/fun/create/qrcode",
        UriKind.Absolute);
    private static readonly Uri SendMessageEndpoint = new(
        "https://wxpusher.zjiecode.com/api/send/message",
        UriKind.Absolute);
    private readonly IWebhookHttpSender _httpSender;
    private readonly IWxPusherRateGate _rateGate;

    /// <summary>Initializes the client.</summary>
    public WxPusherApiClient(IWebhookHttpSender httpSender, IWxPusherRateGate rateGate)
    {
        _httpSender = httpSender;
        _rateGate = rateGate;
    }

    /// <inheritdoc />
    public async Task<WxPusherQrCode> CreateQrCodeAsync(
        string appToken,
        string extra,
        int validTimeSeconds,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(appToken)
            || !ExtraRegex().IsMatch(extra)
            || validTimeSeconds is < 60 or > 2_592_000)
        {
            throw new NotificationProviderException("invalid_wxpusher_pairing_request", retryable: false);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, CreateQrCodeEndpoint)
        {
            Content = JsonContent.Create(new
            {
                appToken,
                extra,
                validTime = validTimeSeconds
            })
        };
        var document = await SendAndParseAsync(request, "wxpusher_qr", cancellationToken).ConfigureAwait(false);
        using (document)
        {
            var root = document.RootElement;
            EnsureBusinessSuccess(root, "wxpusher_qr");
            if (!root.TryGetProperty("data", out var data)
                || data.ValueKind != JsonValueKind.Object
                || !TryGetNonemptyString(data, "code", out var code)
                || !TryGetQrUrl(data, out var url))
            {
                throw new NotificationProviderException("wxpusher_qr_invalid_response", retryable: true);
            }

            return new WxPusherQrCode(code, url);
        }
    }

    /// <inheritdoc />
    public async Task<string?> QueryScannedUidAsync(string code, CancellationToken cancellationToken)
    {
        if (!QrCodeRegex().IsMatch(code))
        {
            throw new NotificationProviderException("invalid_wxpusher_qr_code", retryable: false);
        }

        var endpoint = new Uri(
            "https://wxpusher.zjiecode.com/api/fun/scan-qrcode-uid?code=" + Uri.EscapeDataString(code),
            UriKind.Absolute);
        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
        var document = await SendAndParseAsync(request, "wxpusher_scan", cancellationToken).ConfigureAwait(false);
        using (document)
        {
            var root = document.RootElement;
            EnsureBusinessSuccess(root, "wxpusher_scan");
            if (!root.TryGetProperty("data", out var data)
                || data.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            {
                return null;
            }

            string? uid = null;
            if (data.ValueKind == JsonValueKind.String)
            {
                uid = data.GetString();
            }
            else if (data.ValueKind == JsonValueKind.Object
                && TryGetNonemptyString(data, "uid", out var objectUid))
            {
                uid = objectUid;
            }

            if (string.IsNullOrWhiteSpace(uid))
            {
                return null;
            }

            if (!WxPusherNotificationProvider.IsValidUid(uid))
            {
                throw new NotificationProviderException("wxpusher_scan_invalid_uid", retryable: false);
            }

            return uid;
        }
    }

    /// <inheritdoc />
    public async Task SendAsync(
        string appToken,
        string uid,
        ComposedNotification notification,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);
        if (string.IsNullOrWhiteSpace(appToken) || !WxPusherNotificationProvider.IsValidUid(uid))
        {
            throw new NotificationProviderException("invalid_wxpusher_configuration", retryable: false);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, SendMessageEndpoint)
        {
            Content = JsonContent.Create(new
            {
                appToken,
                content = ComposeHtml(notification),
                summary = Truncate(notification.Title, 100),
                contentType = 2,
                uids = new[] { uid },
                url = NormalizeActionUrl(notification.ActionUrl),
                verifyPayType = 0
            })
        };
        var document = await SendAndParseAsync(request, "wxpusher", cancellationToken).ConfigureAwait(false);
        using (document)
        {
            var root = document.RootElement;
            EnsureBusinessSuccess(root, "wxpusher");
            if (!root.TryGetProperty("data", out var data)
                || data.ValueKind != JsonValueKind.Array
                || data.GetArrayLength() != 1)
            {
                throw new NotificationProviderException("wxpusher_invalid_response", retryable: true);
            }

            var recipient = data[0];
            if (recipient.ValueKind != JsonValueKind.Object
                || !TryGetCode(recipient, out var recipientCode))
            {
                throw new NotificationProviderException("wxpusher_invalid_response", retryable: true);
            }

            if (recipientCode != 1000)
            {
                throw new NotificationProviderException(
                    "wxpusher_recipient_code_" + recipientCode.ToString(CultureInfo.InvariantCulture),
                    retryable: false);
            }
        }
    }

    private async Task<JsonDocument> SendAndParseAsync(
        HttpRequestMessage request,
        string errorPrefix,
        CancellationToken cancellationToken)
    {
        await _rateGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        var response = await _httpSender.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if ((int)response.StatusCode is < 200 or > 299)
        {
            throw new NotificationProviderException(
                errorPrefix + "_http_" + (int)response.StatusCode,
                IsRetryableHttpStatus(response.StatusCode));
        }

        try
        {
            return JsonDocument.Parse(response.Body);
        }
        catch (JsonException exception)
        {
            throw new NotificationProviderException(errorPrefix + "_invalid_response", retryable: true, exception);
        }
    }

    private static void EnsureBusinessSuccess(JsonElement root, string errorPrefix)
    {
        if (root.ValueKind != JsonValueKind.Object || !TryGetCode(root, out var code))
        {
            throw new NotificationProviderException(errorPrefix + "_invalid_response", retryable: true);
        }

        if (code != 1000)
        {
            throw new NotificationProviderException(
                errorPrefix + "_code_" + code.ToString(CultureInfo.InvariantCulture),
                retryable: false);
        }
    }

    private static bool TryGetCode(JsonElement value, out int code)
    {
        code = default;
        return value.TryGetProperty("code", out var codeElement) && codeElement.TryGetInt32(out code);
    }

    private static bool TryGetNonemptyString(JsonElement value, string propertyName, out string result)
    {
        result = string.Empty;
        if (!value.TryGetProperty(propertyName, out var element) || element.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        result = element.GetString()?.Trim() ?? string.Empty;
        return result.Length > 0;
    }

    private static bool TryGetQrUrl(JsonElement data, out Uri url)
    {
        foreach (var propertyName in new[] { "url", "qrCodeUrl", "shortUrl" })
        {
            if (TryGetNonemptyString(data, propertyName, out var value)
                && Uri.TryCreate(value, UriKind.Absolute, out var candidate)
                && candidate.Scheme == Uri.UriSchemeHttps
                && candidate.Host.Equals("wxpusher.zjiecode.com", StringComparison.OrdinalIgnoreCase))
            {
                url = candidate;
                return true;
            }
        }

        url = null!;
        return false;
    }

    private static string ComposeHtml(ComposedNotification notification)
    {
        var title = WebUtility.HtmlEncode(notification.Title);
        var body = WebUtility.HtmlEncode(notification.Body)
            .Replace("\r\n", "<br>", StringComparison.Ordinal)
            .Replace("\n", "<br>", StringComparison.Ordinal);
        return $"<strong>{title}</strong><br>{body}";
    }

    private static string? NormalizeActionUrl(Uri? value) =>
        value is not null
        && (value.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            || value.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            ? value.AbsoluteUri
            : null;

    private static string Truncate(string value, int maximumLength) =>
        value.Length <= maximumLength ? value : value[..maximumLength];

    private static bool IsRetryableHttpStatus(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests
        || (int)statusCode >= 500;

    [GeneratedRegex(@"^[A-Za-z0-9_-]{8,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex ExtraRegex();

    [GeneratedRegex(@"^[A-Za-z0-9_-]{1,256}$", RegexOptions.CultureInvariant)]
    private static partial Regex QrCodeRegex();
}
