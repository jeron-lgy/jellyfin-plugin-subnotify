using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.Subscriptions.Data;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Providers;

/// <summary>Manages the administrator-owned WxPusher standard application credential.</summary>
public interface IWxPusherIntegrationService : IProviderAvailabilityProbe
{
    /// <summary>Gets nonsecret integration state.</summary>
    Task<WxPusherIntegrationStatus> GetStatusAsync(CancellationToken cancellationToken);

    /// <summary>Encrypts and saves a replacement app token.</summary>
    Task<WxPusherIntegrationStatus> ConfigureAsync(string appToken, CancellationToken cancellationToken);

    /// <summary>Deletes the shared credential.</summary>
    Task<bool> DeleteAsync(CancellationToken cancellationToken);

    /// <summary>Gets the plaintext app token only for an outbound provider operation.</summary>
    Task<string?> GetAppTokenAsync(CancellationToken cancellationToken);
}

/// <summary>Nonsecret WxPusher integration state.</summary>
public sealed record WxPusherIntegrationStatus(
    bool Configured,
    bool Enabled,
    string? ConfigHint,
    DateTimeOffset? UpdatedAt);

/// <summary>Encrypted WxPusher integration implementation.</summary>
public sealed partial class WxPusherIntegrationService : IWxPusherIntegrationService
{
    /// <summary>The stable provider key.</summary>
    public const string ProviderKey = "wxpusher";

    string IProviderAvailabilityProbe.Key => ProviderKey;

    private readonly IProviderIntegrationRepository _repository;
    private readonly IProviderIntegrationConfigProtector _protector;
    private readonly TimeProvider _timeProvider;

    /// <summary>Initializes the service.</summary>
    public WxPusherIntegrationService(
        IProviderIntegrationRepository repository,
        IProviderIntegrationConfigProtector protector,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _protector = protector;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public async Task<WxPusherIntegrationStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        var integration = await _repository.GetAsync(ProviderKey, cancellationToken).ConfigureAwait(false);
        if (integration is null || TryReadAppToken(integration) is null)
        {
            return new WxPusherIntegrationStatus(false, false, null, integration?.UpdatedAt);
        }

        return new WxPusherIntegrationStatus(
            true,
            integration.Enabled,
            integration.ConfigHint,
            integration.UpdatedAt);
    }

    /// <inheritdoc />
    public async Task<WxPusherIntegrationStatus> ConfigureAsync(
        string appToken,
        CancellationToken cancellationToken)
    {
        var normalized = appToken?.Trim() ?? string.Empty;
        if (!AppTokenRegex().IsMatch(normalized))
        {
            throw new ArgumentException("WxPusher appToken must start with AT_ and contain only safe token characters.", nameof(appToken));
        }

        var existing = await _repository.GetAsync(ProviderKey, cancellationToken).ConfigureAwait(false);
        var now = _timeProvider.GetUtcNow();
        var configuration = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["appToken"] = normalized
        });
        var hint = "AT_····" + normalized[^Math.Min(4, normalized.Length)..];
        await _repository.UpsertAsync(
            new ProviderIntegration
            {
                Provider = ProviderKey,
                ProtectedConfig = _protector.Protect(configuration),
                ConfigHint = hint,
                Enabled = true,
                CreatedAt = existing?.CreatedAt ?? now,
                UpdatedAt = now
            },
            cancellationToken).ConfigureAwait(false);
        return new WxPusherIntegrationStatus(true, true, hint, now);
    }

    /// <inheritdoc />
    public Task<bool> DeleteAsync(CancellationToken cancellationToken) =>
        _repository.DeleteAsync(ProviderKey, cancellationToken);

    /// <inheritdoc />
    public async Task<string?> GetAppTokenAsync(CancellationToken cancellationToken)
    {
        var integration = await _repository.GetAsync(ProviderKey, cancellationToken).ConfigureAwait(false);
        if (integration is null || !integration.Enabled)
        {
            return null;
        }

        return TryReadAppToken(integration);
    }

    /// <inheritdoc />
    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken)
    {
        var status = await GetStatusAsync(cancellationToken).ConfigureAwait(false);
        return status.Configured && status.Enabled;
    }

    private string? TryReadAppToken(ProviderIntegration integration)
    {
        try
        {
            var configuration = JsonSerializer.Deserialize<Dictionary<string, string>>(
                _protector.Unprotect(integration.ProtectedConfig));
            return configuration is not null
                && configuration.TryGetValue("appToken", out var appToken)
                && AppTokenRegex().IsMatch(appToken)
                    ? appToken
                    : null;
        }
        catch (Exception exception) when (exception is JsonException or CryptographicException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^AT_[A-Za-z0-9_-]{8,253}$", RegexOptions.CultureInvariant)]
    private static partial Regex AppTokenRegex();
}
