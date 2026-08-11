using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.Subscriptions.Data;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Providers;

/// <summary>Manages the administrator-owned ntfy server and publisher credential.</summary>
public interface INtfyIntegrationService : IProviderAvailabilityProbe
{
    /// <summary>Gets nonsecret integration state.</summary>
    Task<NtfyIntegrationStatus> GetStatusAsync(CancellationToken cancellationToken);

    /// <summary>Encrypts and saves a replacement server URL and publisher token.</summary>
    Task<NtfyIntegrationStatus> ConfigureAsync(
        string baseUrl,
        string accessToken,
        string? androidDownloadUrl,
        string? iosDownloadUrl,
        CancellationToken cancellationToken);

    /// <summary>Deletes the shared configuration.</summary>
    Task<bool> DeleteAsync(CancellationToken cancellationToken);

    /// <summary>Gets plaintext connection details only for outbound and provisioning operations.</summary>
    Task<NtfyConnectionConfiguration?> GetConfigurationAsync(CancellationToken cancellationToken);
}

/// <summary>Plaintext ntfy connection details restricted to server-side services.</summary>
public sealed record NtfyConnectionConfiguration(
    Uri BaseUrl,
    string AccessToken,
    Uri AndroidDownloadUrl,
    Uri IosDownloadUrl);

/// <summary>Nonsecret ntfy integration state.</summary>
public sealed record NtfyIntegrationStatus(
    bool Configured,
    bool Enabled,
    string? BaseUrl,
    string? ConfigHint,
    DateTimeOffset? UpdatedAt);

/// <summary>Encrypted ntfy integration implementation.</summary>
public sealed partial class NtfyIntegrationService : INtfyIntegrationService
{
    /// <summary>The stable provider key.</summary>
    public const string ProviderKey = "ntfy";

    /// <summary>Stable China App Store address used when an administrator does not override it.</summary>
    public const string DefaultIosDownloadUrl = "https://apps.apple.com/cn/app/ntfy/id1625396347";

    /// <summary>Stable relative APK path expected on the configured self-hosted ntfy origin.</summary>
    public const string DefaultAndroidDownloadPath = "download/ntfy-android.apk";

    private readonly IProviderIntegrationRepository _repository;
    private readonly IProviderIntegrationConfigProtector _protector;
    private readonly TimeProvider _timeProvider;

    /// <summary>Initializes the service.</summary>
    public NtfyIntegrationService(
        IProviderIntegrationRepository repository,
        IProviderIntegrationConfigProtector protector,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _protector = protector;
        _timeProvider = timeProvider;
    }

    string IProviderAvailabilityProbe.Key => ProviderKey;

    /// <inheritdoc />
    public async Task<NtfyIntegrationStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        var integration = await _repository.GetAsync(ProviderKey, cancellationToken).ConfigureAwait(false);
        var configuration = integration is null ? null : TryReadConfiguration(integration);
        return configuration is null
            ? new NtfyIntegrationStatus(false, false, null, null, integration?.UpdatedAt)
            : new NtfyIntegrationStatus(
                true,
                integration!.Enabled,
                configuration.BaseUrl.AbsoluteUri,
                integration.ConfigHint,
                integration.UpdatedAt);
    }

    /// <inheritdoc />
    public async Task<NtfyIntegrationStatus> ConfigureAsync(
        string baseUrl,
        string accessToken,
        string? androidDownloadUrl,
        string? iosDownloadUrl,
        CancellationToken cancellationToken)
    {
        if (!TryNormalizeBaseUrl(baseUrl, out var normalizedBaseUrl))
        {
            throw new ArgumentException("ntfy base URL must be an absolute HTTPS origin.", nameof(baseUrl));
        }

        var normalizedToken = accessToken?.Trim() ?? string.Empty;
        if (!AccessTokenRegex().IsMatch(normalizedToken))
        {
            throw new ArgumentException("ntfy access token must be a generated tk_ token.", nameof(accessToken));
        }

        if (!TryNormalizeDownloadUrl(
                androidDownloadUrl,
                CreateDefaultAndroidDownloadUrl(normalizedBaseUrl),
                out var normalizedAndroidDownloadUrl))
        {
            throw new ArgumentException("ntfy Android download URL must be absolute HTTPS.", nameof(androidDownloadUrl));
        }

        if (!TryNormalizeDownloadUrl(
                iosDownloadUrl,
                new Uri(DefaultIosDownloadUrl),
                out var normalizedIosDownloadUrl))
        {
            throw new ArgumentException("ntfy iOS download URL must be absolute HTTPS.", nameof(iosDownloadUrl));
        }

        var existing = await _repository.GetAsync(ProviderKey, cancellationToken).ConfigureAwait(false);
        var now = _timeProvider.GetUtcNow();
        var serialized = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["baseUrl"] = normalizedBaseUrl.AbsoluteUri,
            ["accessToken"] = normalizedToken,
            ["androidDownloadUrl"] = normalizedAndroidDownloadUrl.AbsoluteUri,
            ["iosDownloadUrl"] = normalizedIosDownloadUrl.AbsoluteUri
        });
        var hint = normalizedBaseUrl.Host + " · tk_····" + normalizedToken[^4..];
        await _repository.UpsertAsync(
            new ProviderIntegration
            {
                Provider = ProviderKey,
                ProtectedConfig = _protector.Protect(serialized),
                ConfigHint = hint,
                Enabled = true,
                CreatedAt = existing?.CreatedAt ?? now,
                UpdatedAt = now
            },
            cancellationToken).ConfigureAwait(false);
        return new NtfyIntegrationStatus(true, true, normalizedBaseUrl.AbsoluteUri, hint, now);
    }

    /// <inheritdoc />
    public Task<bool> DeleteAsync(CancellationToken cancellationToken) =>
        _repository.DeleteAsync(ProviderKey, cancellationToken);

    /// <inheritdoc />
    public async Task<NtfyConnectionConfiguration?> GetConfigurationAsync(CancellationToken cancellationToken)
    {
        var integration = await _repository.GetAsync(ProviderKey, cancellationToken).ConfigureAwait(false);
        return integration is null || !integration.Enabled ? null : TryReadConfiguration(integration);
    }

    /// <inheritdoc />
    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken) =>
        await GetConfigurationAsync(cancellationToken).ConfigureAwait(false) is not null;

    /// <summary>Normalizes an administrator-supplied ntfy origin.</summary>
    public static bool TryNormalizeBaseUrl(string? value, out Uri normalized)
    {
        normalized = null!;
        if (!Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var candidate)
            || candidate.Scheme != Uri.UriSchemeHttps
            || string.IsNullOrWhiteSpace(candidate.Host)
            || !string.IsNullOrEmpty(candidate.UserInfo)
            || !string.IsNullOrEmpty(candidate.Query)
            || !string.IsNullOrEmpty(candidate.Fragment)
            || (candidate.AbsolutePath.Length > 1 && candidate.AbsolutePath.Trim('/') is not ""))
        {
            return false;
        }

        var builder = new UriBuilder(candidate)
        {
            Path = "/",
            Query = string.Empty,
            Fragment = string.Empty
        };
        normalized = builder.Uri;
        return true;
    }

    /// <summary>Creates the default same-origin Android APK address for an ntfy server.</summary>
    public static Uri CreateDefaultAndroidDownloadUrl(Uri baseUrl) =>
        new(baseUrl, DefaultAndroidDownloadPath);

    /// <summary>Normalizes a public app download URL, using the supplied trusted fallback when blank.</summary>
    public static bool TryNormalizeDownloadUrl(string? value, Uri fallback, out Uri normalized)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        normalized = null!;
        var rawValue = string.IsNullOrWhiteSpace(value) ? fallback.AbsoluteUri : value.Trim();
        if (!Uri.TryCreate(rawValue, UriKind.Absolute, out var candidate)
            || candidate.Scheme != Uri.UriSchemeHttps
            || string.IsNullOrWhiteSpace(candidate.Host)
            || !string.IsNullOrEmpty(candidate.UserInfo)
            || !string.IsNullOrEmpty(candidate.Fragment))
        {
            return false;
        }

        normalized = candidate;
        return true;
    }

    private NtfyConnectionConfiguration? TryReadConfiguration(ProviderIntegration integration)
    {
        try
        {
            var values = JsonSerializer.Deserialize<Dictionary<string, string>>(
                _protector.Unprotect(integration.ProtectedConfig));
            if (values is null
                || !values.TryGetValue("baseUrl", out var baseUrl)
                || !values.TryGetValue("accessToken", out var accessToken)
                || !TryNormalizeBaseUrl(baseUrl, out var normalizedBaseUrl)
                || !AccessTokenRegex().IsMatch(accessToken))
            {
                return null;
            }

            values.TryGetValue("androidDownloadUrl", out var androidDownloadUrl);
            values.TryGetValue("iosDownloadUrl", out var iosDownloadUrl);
            if (!TryNormalizeDownloadUrl(
                    androidDownloadUrl,
                    CreateDefaultAndroidDownloadUrl(normalizedBaseUrl),
                    out var normalizedAndroidDownloadUrl)
                || !TryNormalizeDownloadUrl(
                    iosDownloadUrl,
                    new Uri(DefaultIosDownloadUrl),
                    out var normalizedIosDownloadUrl))
            {
                return null;
            }

            return new NtfyConnectionConfiguration(
                normalizedBaseUrl,
                accessToken,
                normalizedAndroidDownloadUrl,
                normalizedIosDownloadUrl);
        }
        catch (Exception exception) when (exception is JsonException or CryptographicException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^tk_[A-Za-z0-9]{29}$", RegexOptions.CultureInvariant)]
    private static partial Regex AccessTokenRegex();
}
