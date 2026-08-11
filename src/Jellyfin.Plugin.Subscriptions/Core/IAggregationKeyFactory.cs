using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Core;

/// <summary>Produces stable logical aggregation keys.</summary>
public interface IAggregationKeyFactory
{
    /// <summary>Creates a movie item key or an episode Series/window key.</summary>
    string Create(ResolvedMedia media, DateTimeOffset eventTime, TimeSpan batchWindow);
}
