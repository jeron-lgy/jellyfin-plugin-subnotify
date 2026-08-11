namespace Jellyfin.Plugin.Subscriptions.Data;

/// <summary>Protects provider configuration before it reaches SQLite.</summary>
public interface IChannelConfigProtector
{
    /// <summary>Protects a serialized provider configuration.</summary>
    string Protect(string plaintext);

    /// <summary>Unprotects a serialized provider configuration for dispatch only.</summary>
    string Unprotect(string protectedValue);
}
