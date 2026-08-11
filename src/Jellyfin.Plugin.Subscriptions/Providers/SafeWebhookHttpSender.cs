using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Jellyfin.Plugin.Subscriptions.Providers;

/// <summary>Pins public DNS results and disables redirects before sending user-configured webhooks.</summary>
public sealed class SafeWebhookHttpSender : IWebhookHttpSender
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);
    private const int MaxResponseBodyBytes = 64 * 1024;

    /// <inheritdoc />
    public async Task<WebhookHttpResponse> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var endpoint = request.RequestUri;
        if (endpoint is null
            || !endpoint.IsAbsoluteUri
            || (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps)
            || !string.IsNullOrEmpty(endpoint.UserInfo))
        {
            throw new NotificationProviderException("invalid_webhook_url", retryable: false);
        }

        IPAddress[] addresses;
        try
        {
            addresses = await Dns.GetHostAddressesAsync(endpoint.DnsSafeHost, cancellationToken).ConfigureAwait(false);
        }
        catch (SocketException exception)
        {
            throw new NotificationProviderException("webhook_dns_error", retryable: true, exception);
        }

        if (addresses.Length == 0 || addresses.Any(address => !IsPublicAddress(address)))
        {
            throw new NotificationProviderException("webhook_target_not_public", retryable: false);
        }

        using var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.None,
            ConnectCallback = (context, token) => ConnectAsync(addresses, context.DnsEndPoint.Port, token),
            MaxResponseHeadersLength = 32,
            UseCookies = false,
            UseProxy = false
        };
        using var client = new HttpClient(handler)
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(RequestTimeout);
        try
        {
            using var response = await client.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeoutSource.Token).ConfigureAwait(false);
            var body = await ReadBoundedBodyAsync(response.Content, timeoutSource.Token).ConfigureAwait(false);
            return new WebhookHttpResponse(response.StatusCode, body);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new NotificationProviderException("webhook_timeout", retryable: true, exception);
        }
        catch (HttpRequestException exception)
        {
            throw new NotificationProviderException("webhook_transport_error", retryable: true, exception);
        }
    }

    private static async Task<string> ReadBoundedBodyAsync(
        HttpContent content,
        CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var buffer = new byte[MaxResponseBodyBytes];
        var total = 0;
        while (total < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), cancellationToken)
                .ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return Encoding.UTF8.GetString(buffer, 0, total);
    }

    internal static bool IsPublicAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var value = BinaryPrimitives.ReadUInt32BigEndian(address.GetAddressBytes());
            return !IsInRange(value, 0x00000000, 8)
                && !IsInRange(value, 0x0A000000, 8)
                && !IsInRange(value, 0x64400000, 10)
                && !IsInRange(value, 0x7F000000, 8)
                && !IsInRange(value, 0xA9FE0000, 16)
                && !IsInRange(value, 0xAC100000, 12)
                && !IsInRange(value, 0xC0000000, 24)
                && !IsInRange(value, 0xC0000200, 24)
                && !IsInRange(value, 0xC0A80000, 16)
                && !IsInRange(value, 0xC6120000, 15)
                && !IsInRange(value, 0xC6336400, 24)
                && !IsInRange(value, 0xCB007100, 24)
                && value < 0xE0000000;
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return false;
        }

        var bytes = address.GetAddressBytes();
        return !IPAddress.IsLoopback(address)
            && !address.Equals(IPAddress.IPv6Any)
            && !address.IsIPv6LinkLocal
            && !address.IsIPv6Multicast
            && !address.IsIPv6SiteLocal
            && (bytes[0] & 0xFE) != 0xFC;
    }

    private static bool IsInRange(uint value, uint network, int prefixLength)
    {
        var mask = uint.MaxValue << (32 - prefixLength);
        return (value & mask) == network;
    }

    private static async ValueTask<Stream> ConnectAsync(
        IReadOnlyList<IPAddress> addresses,
        int port,
        CancellationToken cancellationToken)
    {
        Exception? lastException = null;
        foreach (var address in addresses)
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
            {
                NoDelay = true
            };
            try
            {
                await socket.ConnectAsync(address, port, cancellationToken).ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (Exception exception) when (exception is SocketException or OperationCanceledException)
            {
                socket.Dispose();
                lastException = exception;
                if (exception is OperationCanceledException)
                {
                    throw;
                }
            }
        }

        throw new HttpRequestException("No validated webhook address accepted the connection.", lastException);
    }
}
