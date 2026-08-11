using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Data;

/// <summary>Persists administrator-owned provider integrations without exposing their plaintext configuration.</summary>
public interface IProviderIntegrationRepository
{
    /// <summary>Gets one provider integration.</summary>
    Task<ProviderIntegration?> GetAsync(string provider, CancellationToken cancellationToken);

    /// <summary>Creates or replaces one provider integration.</summary>
    Task UpsertAsync(ProviderIntegration integration, CancellationToken cancellationToken);

    /// <summary>Deletes one provider integration and its protected configuration.</summary>
    Task<bool> DeleteAsync(string provider, CancellationToken cancellationToken);
}
