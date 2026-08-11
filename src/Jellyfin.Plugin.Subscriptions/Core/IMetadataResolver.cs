using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Core;

/// <summary>Re-reads complete Jellyfin metadata after the ItemAdded delay.</summary>
public interface IMetadataResolver
{
    /// <summary>Resolves a supported item or returns null when it is missing, changed type, or lacks a safe library scope.</summary>
    Task<ResolvedMedia?> ResolveAsync(
        Guid itemId,
        SupportedMediaKind expectedKind,
        CancellationToken cancellationToken);
}
