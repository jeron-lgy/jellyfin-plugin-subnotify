using System.Security.Cryptography;
using System.Text.Json;
using Jellyfin.Plugin.Subscriptions.Data;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Providers;

/// <summary>Creates and reveals user-owned capability topics for ntfy clients.</summary>
public interface INtfyChannelProvisioningService
{
    /// <summary>Creates a new encrypted ntfy channel for the current Jellyfin user.</summary>
    Task<NtfyChannelProvisioning> ProvisionAsync(
        Guid userId,
        NotificationChannelSetupOptions options,
        CancellationToken cancellationToken);

    /// <summary>Gets provisioning details only for a current-user-owned ntfy channel.</summary>
    Task<NtfyChannelProvisioning?> GetAsync(
        Guid userId,
        Guid channelId,
        CancellationToken cancellationToken);
}

/// <summary>One explicit user-owned ntfy subscription capability.</summary>
public sealed record NtfyChannelProvisioning(
    Guid ChannelId,
    string ServerUrl,
    string Topic,
    string AndroidDeepLink,
    string WebTopicUrl,
    string AndroidDownloadUrl,
    string IosDownloadUrl,
    bool RequiresReprovisioning);

/// <summary>Persists random ntfy topics while keeping ordinary channel listings nonsecret.</summary>
public sealed class NtfyChannelProvisioningService : INtfyChannelProvisioningService
{
    private readonly INtfyIntegrationService _integrationService;
    private readonly INotificationChannelRepository _channelRepository;
    private readonly IChannelConfigProtector _channelConfigProtector;
    private readonly INotificationProviderCatalog _providerCatalog;
    private readonly TimeProvider _timeProvider;

    /// <summary>Initializes the provisioning service.</summary>
    public NtfyChannelProvisioningService(
        INtfyIntegrationService integrationService,
        INotificationChannelRepository channelRepository,
        IChannelConfigProtector channelConfigProtector,
        INotificationProviderCatalog providerCatalog,
        TimeProvider timeProvider)
    {
        _integrationService = integrationService;
        _channelRepository = channelRepository;
        _channelConfigProtector = channelConfigProtector;
        _providerCatalog = providerCatalog;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public async Task<NtfyChannelProvisioning> ProvisionAsync(
        Guid userId,
        NotificationChannelSetupOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var integration = await _integrationService.GetConfigurationAsync(cancellationToken).ConfigureAwait(false);
        if (integration is null)
        {
            throw new NotificationProviderException("ntfy_admin_not_configured", retryable: false);
        }

        if (!_providerCatalog.TryGet(NtfyIntegrationService.ProviderKey, out var provider) || provider is null)
        {
            throw new NotificationProviderException("provider_unavailable", retryable: false);
        }

        var topic = CreateTopic();
        var values = new Dictionary<string, string>
        {
            ["topic"] = topic,
            ["baseUrl"] = integration.BaseUrl.AbsoluteUri
        };
        if (!provider.TryValidateConfiguration(values, out _))
        {
            throw new NotificationProviderException("invalid_ntfy_channel", retryable: false);
        }

        var now = _timeProvider.GetUtcNow();
        var channel = new NotificationChannel
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Name = options.Name.Trim(),
            NotificationSourceName = NotificationSource.NormalizeOrDefault(options.NotificationSourceName),
            Provider = NtfyIntegrationService.ProviderKey,
            ProtectedConfig = _channelConfigProtector.Protect(JsonSerializer.Serialize(values)),
            ConfigHint = provider.CreateConfigHint(values),
            PrivacyLevel = options.PrivacyLevel,
            Enabled = true,
            IsDefault = options.IsDefault,
            CreatedAt = now,
            UpdatedAt = now
        };
        await _channelRepository.CreateAsync(channel, cancellationToken).ConfigureAwait(false);
        return CreateResponse(
            channel.Id,
            integration.BaseUrl,
            topic,
            integration.AndroidDownloadUrl,
            integration.IosDownloadUrl,
            requiresReprovisioning: false);
    }

    /// <inheritdoc />
    public async Task<NtfyChannelProvisioning?> GetAsync(
        Guid userId,
        Guid channelId,
        CancellationToken cancellationToken)
    {
        var channel = await _channelRepository.GetAsync(userId, channelId, cancellationToken).ConfigureAwait(false);
        if (channel is null
            || !channel.Provider.Equals(NtfyIntegrationService.ProviderKey, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            var values = JsonSerializer.Deserialize<Dictionary<string, string>>(
                _channelConfigProtector.Unprotect(channel.ProtectedConfig));
            if (values is null
                || !NtfyNotificationProvider.TryReadChannelConfiguration(values, out var topic, out var channelBaseUrl))
            {
                throw new NotificationProviderException("invalid_ntfy_channel", retryable: false);
            }

            var integration = await _integrationService.GetConfigurationAsync(cancellationToken).ConfigureAwait(false);
            var changed = integration is null
                || Uri.Compare(
                    integration.BaseUrl,
                    channelBaseUrl,
                    UriComponents.SchemeAndServer,
                    UriFormat.SafeUnescaped,
                    StringComparison.OrdinalIgnoreCase) != 0;
            return CreateResponse(
                channel.Id,
                channelBaseUrl,
                topic,
                integration?.AndroidDownloadUrl ?? NtfyIntegrationService.CreateDefaultAndroidDownloadUrl(channelBaseUrl),
                integration?.IosDownloadUrl ?? new Uri(NtfyIntegrationService.DefaultIosDownloadUrl),
                changed);
        }
        catch (JsonException exception)
        {
            throw new NotificationProviderException("invalid_ntfy_channel", retryable: false, exception);
        }
    }

    private static NtfyChannelProvisioning CreateResponse(
        Guid channelId,
        Uri baseUrl,
        string topic,
        Uri androidDownloadUrl,
        Uri iosDownloadUrl,
        bool requiresReprovisioning)
    {
        var authority = baseUrl.Authority;
        var display = Uri.EscapeDataString("Jellyfin 通知");
        return new NtfyChannelProvisioning(
            channelId,
            baseUrl.AbsoluteUri.TrimEnd('/'),
            topic,
            $"ntfy://{authority}/{topic}?display={display}",
            new Uri(baseUrl, topic).AbsoluteUri,
            androidDownloadUrl.AbsoluteUri,
            iosDownloadUrl.AbsoluteUri,
            requiresReprovisioning);
    }

    private static string CreateTopic() =>
        "jfs-" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(24))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
