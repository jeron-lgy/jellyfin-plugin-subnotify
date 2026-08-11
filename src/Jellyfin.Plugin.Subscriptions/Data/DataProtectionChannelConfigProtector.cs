using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Subscriptions.Data;

/// <summary>Uses the plugin-owned persistent Data Protection key ring.</summary>
public sealed class DataProtectionChannelConfigProtector : IChannelConfigProtector
{
    private readonly IDataProtector _protector;
    private readonly ILogger<DataProtectionChannelConfigProtector> _logger;

    /// <summary>Initializes a purpose-isolated protector.</summary>
    public DataProtectionChannelConfigProtector(
        ISubNotifyDataProtectionProvider provider,
        ILogger<DataProtectionChannelConfigProtector> logger)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(logger);
        _protector = provider.CreateProtector("Jellyfin.Plugin.Subscriptions", "NotificationChannelConfig", "v1");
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
                "Jellyfin SubNotify could not decrypt a notification channel configuration; the key ring is missing or invalid and access was denied");
            throw;
        }
    }
}
