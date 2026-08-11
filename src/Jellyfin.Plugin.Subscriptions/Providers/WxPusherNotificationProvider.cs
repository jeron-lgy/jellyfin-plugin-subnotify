using System.Text.RegularExpressions;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Providers;

/// <summary>Sends privacy-filtered notifications through one shared WxPusher standard application.</summary>
public sealed partial class WxPusherNotificationProvider : INotificationProvider
{
    private readonly IWxPusherIntegrationService _integrationService;
    private readonly IWxPusherApiClient _apiClient;

    /// <summary>Initializes the provider.</summary>
    public WxPusherNotificationProvider(
        IWxPusherIntegrationService integrationService,
        IWxPusherApiClient apiClient)
    {
        _integrationService = integrationService;
        _apiClient = apiClient;
    }

    /// <inheritdoc />
    public string Key => WxPusherIntegrationService.ProviderKey;

    /// <inheritdoc />
    public bool TryValidateConfiguration(
        IReadOnlyDictionary<string, string> configuration,
        out string? error)
    {
        if (!configuration.TryGetValue("uid", out var uid) || !IsValidUid(uid))
        {
            error = "WxPusher requires a UID created by the pairing flow.";
            return false;
        }

        error = null;
        return true;
    }

    /// <inheritdoc />
    public string? CreateConfigHint(IReadOnlyDictionary<string, string> configuration)
    {
        if (!configuration.TryGetValue("uid", out var uid) || !IsValidUid(uid))
        {
            return null;
        }

        uid = uid.Trim();
        return "WxPusher ····" + uid[^Math.Min(4, uid.Length)..];
    }

    /// <inheritdoc />
    public async Task SendAsync(
        ComposedNotification notification,
        IReadOnlyDictionary<string, string> protectedConfiguration,
        CancellationToken cancellationToken)
    {
        if (!protectedConfiguration.TryGetValue("uid", out var uid) || !IsValidUid(uid))
        {
            throw new NotificationProviderException("invalid_wxpusher_uid", retryable: false);
        }

        var appToken = await _integrationService.GetAppTokenAsync(cancellationToken).ConfigureAwait(false);
        if (appToken is null)
        {
            throw new NotificationProviderException("wxpusher_admin_not_configured", retryable: false);
        }

        await _apiClient.SendAsync(appToken, uid.Trim(), notification, cancellationToken).ConfigureAwait(false);
    }

    internal static bool IsValidUid(string? value) =>
        !string.IsNullOrWhiteSpace(value) && UidRegex().IsMatch(value.Trim());

    [GeneratedRegex(@"^UID_[A-Za-z0-9_-]{6,252}$", RegexOptions.CultureInvariant)]
    private static partial Regex UidRegex();
}
