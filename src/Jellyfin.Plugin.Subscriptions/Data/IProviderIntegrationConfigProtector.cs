namespace Jellyfin.Plugin.Subscriptions.Data;

/// <summary>Protects administrator-owned provider integration secrets with a distinct purpose.</summary>
public interface IProviderIntegrationConfigProtector
{
    /// <summary>Protects serialized integration configuration.</summary>
    string Protect(string plaintext);

    /// <summary>Unprotects serialized integration configuration only for provider operations.</summary>
    string Unprotect(string protectedValue);
}
