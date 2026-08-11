using Microsoft.AspNetCore.DataProtection;

namespace Jellyfin.Plugin.Subscriptions.Data;

/// <summary>Provides plugin-isolated Data Protection backed by Jellyfin's persistent data path.</summary>
public interface ISubNotifyDataProtectionProvider : IDataProtectionProvider
{
    /// <summary>Gets the absolute directory containing the plugin key ring.</summary>
    string KeyRingPath { get; }
}
