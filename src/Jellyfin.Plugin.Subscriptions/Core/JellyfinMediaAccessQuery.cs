using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
#if JELLYFIN_LEGACY
using JellyfinUser = Jellyfin.Data.Entities.User;
#else
using JellyfinUser = Jellyfin.Database.Implementations.Entities.User;
#endif

namespace Jellyfin.Plugin.Subscriptions.Core;

/// <summary>Jellyfin host implementation of the media authorization queries.</summary>
public sealed class JellyfinMediaAccessQuery : IJellyfinMediaAccessQuery
{
    private static readonly BaseItemKind[] ActorMediaKinds =
        [BaseItemKind.Movie, BaseItemKind.Episode, BaseItemKind.Series];

    private static readonly BaseItemKind[] TaggedMediaKinds =
        [BaseItemKind.Movie, BaseItemKind.Episode];

    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;

    /// <summary>Initializes the Jellyfin access query adapter.</summary>
    public JellyfinMediaAccessQuery(IUserManager userManager, ILibraryManager libraryManager)
    {
        _userManager = userManager;
        _libraryManager = libraryManager;
    }

    /// <inheritdoc />
    public bool UserExists(Guid userId) => TryGetUser(userId, out _);

    /// <inheritdoc />
    public bool CanAccessLibrary(Guid userId, Guid libraryId)
    {
        if (!TryGetUser(userId, out var user))
        {
            return false;
        }

        var folder = _libraryManager.GetItemById<Folder>(libraryId, user);
        return folder is ICollectionFolder && folder.IsVisibleStandalone(user);
    }

    /// <inheritdoc />
    public bool HasAccessibleActorMedia(Guid userId, Guid actorId, Guid? libraryId)
    {
        if (!TryGetQueryScope(userId, libraryId, out var user, out var ancestorIds))
        {
            return false;
        }

        return HasAccessibleMedia(
            user,
            ancestorIds,
            ActorMediaKinds,
            personIds: [actorId],
            tags: []);
    }

    /// <inheritdoc />
    public bool HasAccessibleTaggedMedia(Guid userId, string tag, Guid? libraryId)
    {
        if (!TryGetQueryScope(userId, libraryId, out var user, out var ancestorIds))
        {
            return false;
        }

        return HasAccessibleMedia(
            user,
            ancestorIds,
            TaggedMediaKinds,
            personIds: [],
            tags: [tag]);
    }

    /// <inheritdoc />
    public bool CanAccessItem(Guid userId, Guid itemId)
    {
        if (!TryGetUser(userId, out var user))
        {
            return false;
        }

        var item = _libraryManager.GetItemById<BaseItem>(itemId, user);
        return item is not null && item.IsVisibleStandalone(user);
    }

    private bool TryGetUser(Guid userId, out JellyfinUser user)
    {
        user = _userManager.GetUserById(userId)!;
        return user is not null;
    }

    private bool TryGetQueryScope(
        Guid userId,
        Guid? libraryId,
        out JellyfinUser user,
        out Guid[] ancestorIds)
    {
        ancestorIds = [];
        if (!TryGetUser(userId, out user))
        {
            return false;
        }

        if (libraryId.HasValue)
        {
            var library = _libraryManager.GetItemById<Folder>(libraryId.Value, user);
            if (library is not ICollectionFolder || !library.IsVisibleStandalone(user))
            {
                return false;
            }

            ancestorIds = [library.Id];
            return true;
        }

        var currentUser = user;
        ancestorIds = _libraryManager.GetUserRootFolder()
            .GetChildren(currentUser, true)
            .Where(item => item is Folder && item.IsVisibleStandalone(currentUser))
            .Select(item => item.Id)
            .ToArray();
        return ancestorIds.Length > 0;
    }

    private bool HasAccessibleMedia(
        JellyfinUser user,
        Guid[] ancestorIds,
        BaseItemKind[] itemKinds,
        Guid[] personIds,
        string[] tags)
    {
        var query = new InternalItemsQuery(user)
        {
            Recursive = true,
            Limit = 1,
            EnableTotalRecordCount = false,
            IncludeItemTypes = itemKinds,
            AncestorIds = ancestorIds,
            PersonIds = personIds,
            Tags = tags
        };

        return _libraryManager.GetItemsResult(query).Items.Count > 0;
    }
}
