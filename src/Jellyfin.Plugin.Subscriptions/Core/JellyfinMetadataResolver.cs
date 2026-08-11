using Jellyfin.Data.Enums;
using Jellyfin.Plugin.Subscriptions.Domain;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.Subscriptions.Core;

/// <summary>Jellyfin host metadata resolver for Movie and Episode ItemAdded events.</summary>
public sealed class JellyfinMetadataResolver : IMetadataResolver
{
    private readonly ILibraryManager _libraryManager;

    /// <summary>Initializes the resolver.</summary>
    public JellyfinMetadataResolver(ILibraryManager libraryManager)
    {
        _libraryManager = libraryManager;
    }

    /// <inheritdoc />
    public Task<ResolvedMedia?> ResolveAsync(
        Guid itemId,
        SupportedMediaKind expectedKind,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var item = _libraryManager.GetItemById(itemId);
        if (item is null || item.IsVirtualItem || !KindMatches(item, expectedKind))
        {
            return Task.FromResult<ResolvedMedia?>(null);
        }

        var library = _libraryManager.GetCollectionFolders(item)
            .Where(folder => folder is ICollectionFolder)
            .OrderBy(folder => folder.Id)
            .FirstOrDefault();
        if (library is null)
        {
            return Task.FromResult<ResolvedMedia?>(null);
        }

        var personIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var actorNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddActors(item, personIds, actorNames);

        Guid? seriesId = null;
        string? seriesName = null;
        if (item is Episode episode)
        {
            if (episode.SeriesId == Guid.Empty)
            {
                return Task.FromResult<ResolvedMedia?>(null);
            }

            seriesId = episode.SeriesId;
            seriesName = episode.SeriesName;
            var series = _libraryManager.GetItemById<Series>(episode.SeriesId);
            if (series is not null)
            {
                seriesName = series.Name;
                AddActors(series, personIds, actorNames);
            }
        }

        var tags = new HashSet<string>(item.Tags ?? [], StringComparer.OrdinalIgnoreCase);
        var genres = new HashSet<string>(item.Genres ?? [], StringComparer.OrdinalIgnoreCase);
        var media = new ResolvedMedia
        {
            ItemId = item.Id,
            Kind = expectedKind,
            Title = string.IsNullOrWhiteSpace(item.Name) ? item.Id.ToString("D") : item.Name,
            OriginalTitle = NullIfWhiteSpace(item.OriginalTitle),
            ProductionYear = item.ProductionYear,
            Overview = NullIfWhiteSpace(item.Overview),
            CommunityRating = item.CommunityRating,
            RunTimeTicks = item.RunTimeTicks,
            LibraryId = library.Id,
            LibraryName = string.IsNullOrWhiteSpace(library.Name) ? library.Id.ToString("D") : library.Name,
            SeriesId = seriesId,
            SeriesName = seriesName,
            SeasonNumber = item is Episode resolvedEpisode ? resolvedEpisode.ParentIndexNumber : null,
            EpisodeNumber = item is Episode resolvedEpisodeNumber ? resolvedEpisodeNumber.IndexNumber : null,
            PersonIds = personIds,
            ActorNames = actorNames,
            Genres = genres,
            Tags = tags
        };
        return Task.FromResult<ResolvedMedia?>(media);
    }

    private static bool KindMatches(BaseItem item, SupportedMediaKind expectedKind) => expectedKind switch
    {
        SupportedMediaKind.Movie => item is Movie,
        SupportedMediaKind.Episode => item is Episode,
        _ => false
    };

    private void AddActors(BaseItem item, ISet<string> personIds, ISet<string> actorNames)
    {
        foreach (var person in _libraryManager.GetPeople(item).Where(person => person.IsType(PersonKind.Actor)))
        {
#if JELLYFIN_LEGACY
            var personItem = string.IsNullOrWhiteSpace(person.Name) ? null : _libraryManager.GetPerson(person.Name);
            if (personItem is not null && personItem.Id != Guid.Empty)
            {
                personIds.Add(personItem.Id.ToString("D"));
            }
#else
            if (person.Id != Guid.Empty)
            {
                personIds.Add(person.Id.ToString("D"));
            }
#endif

            if (!string.IsNullOrWhiteSpace(person.Name))
            {
                actorNames.Add(person.Name.Trim());
            }
        }
    }

    private static string? NullIfWhiteSpace(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
