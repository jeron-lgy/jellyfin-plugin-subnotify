namespace Jellyfin.Plugin.Subscriptions.Domain;

/// <summary>Metadata resolved after the ItemAdded delay.</summary>
public sealed record ResolvedMedia
{
    /// <summary>Gets the Jellyfin item ID.</summary>
    public required Guid ItemId { get; init; }

    /// <summary>Gets the supported media kind.</summary>
    public required SupportedMediaKind Kind { get; init; }

    /// <summary>Gets the item title.</summary>
    public required string Title { get; init; }

    /// <summary>Gets the optional original title supplied by Jellyfin metadata.</summary>
    public string? OriginalTitle { get; init; }

    /// <summary>Gets the optional production year supplied by Jellyfin metadata.</summary>
    public int? ProductionYear { get; init; }

    /// <summary>Gets the optional overview supplied by Jellyfin metadata.</summary>
    public string? Overview { get; init; }

    /// <summary>Gets the optional community rating supplied by Jellyfin metadata.</summary>
    public float? CommunityRating { get; init; }

    /// <summary>Gets the optional runtime in Jellyfin ticks.</summary>
    public long? RunTimeTicks { get; init; }

    /// <summary>Gets the containing library ID.</summary>
    public required Guid LibraryId { get; init; }

    /// <summary>Gets the containing library name.</summary>
    public required string LibraryName { get; init; }

    /// <summary>Gets the Series ID for an episode.</summary>
    public Guid? SeriesId { get; init; }

    /// <summary>Gets the Series name for an episode.</summary>
    public string? SeriesName { get; init; }

    /// <summary>Gets the season number for an episode.</summary>
    public int? SeasonNumber { get; init; }

    /// <summary>Gets the episode number for an episode.</summary>
    public int? EpisodeNumber { get; init; }

    /// <summary>Gets actor/person IDs, including validated Series fallback for episodes.</summary>
    public IReadOnlySet<string> PersonIds { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets actor names from the same Jellyfin metadata used for matching.</summary>
    public IReadOnlySet<string> ActorNames { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets genres supplied by Jellyfin metadata.</summary>
    public IReadOnlySet<string> Genres { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets exact tags.</summary>
    public IReadOnlySet<string> Tags { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets an optional authenticated Jellyfin image URL.</summary>
    public Uri? ImageUrl { get; init; }

    /// <summary>Gets an optional Jellyfin Web details URL.</summary>
    public Uri? DetailsUrl { get; init; }
}
