using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Subscriptions.Data;

/// <summary>Uses the plugin-owned persistent key ring for shared provider credentials.</summary>
public sealed class DataProtectionProviderIntegrationConfigProtector : IProviderIntegrationConfigProtector
{
    private readonly IDataProtector _protector;
    private readonly ILogger<DataProtectionProviderIntegrationConfigProtector> _logger;

    /// <summary>Initializes a purpose-isolated protector.</summary>
    public DataProtectionProviderIntegrationConfigProtector(
        ISubNotifyDataProtectionProvider provider,
        ILogger<DataProtectionProviderIntegrationConfigProtector> logger)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(logger);
        _protector = provider.CreateProtector("Jellyfin.Plugin.Subscriptions", "ProviderIntegrationConfig", "v1");
        _logger = logger;
    }

    /// <inheritdoc />
    public string Protect(string plaintext)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(plaintext);
        return _protector.Protect(plaintext);
    }

    /// <inheritdoc />
    public string Unprotect(string protectedValue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedValue);
        try
        {
            return _protector.Unprotect(protectedValue);
        }
        catch (CryptographicException)
        {
            _logger.LogError(
                "Jellyfin SubNotify could not decrypt a provider integration configuration; the key ring is missing or invalid and access was denied");
            throw;
        }
    }
}
