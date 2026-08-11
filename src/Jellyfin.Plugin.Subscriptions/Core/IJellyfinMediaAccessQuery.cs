namespace Jellyfin.Plugin.Subscriptions.Core;

/// <summary>
/// Provides the narrow Jellyfin-version-specific queries used by the authorization policy.
/// Keeping these operations separate makes the policy independently testable and localizes
/// the API surface that must be revalidated on each Jellyfin upgrade.
/// </summary>
public interface IJellyfinMediaAccessQuery
{
    /// <summary>Checks whether the Jellyfin user still exists.</summary>
    bool UserExists(Guid userId);

    /// <summary>Checks whether a collection folder is visible to the user.</summary>
    bool CanAccessLibrary(Guid userId, Guid libraryId);

    /// <summary>Checks for accessible Movie, Episode, or Series media linked to a person.</summary>
    bool HasAccessibleActorMedia(Guid userId, Guid actorId, Guid? libraryId);

    /// <summary>Checks for accessible Movie or Episode media carrying an exact tag.</summary>
    bool HasAccessibleTaggedMedia(Guid userId, string tag, Guid? libraryId);

    /// <summary>Checks whether an item remains visible immediately before delivery.</summary>
    bool CanAccessItem(Guid userId, Guid itemId);
}
