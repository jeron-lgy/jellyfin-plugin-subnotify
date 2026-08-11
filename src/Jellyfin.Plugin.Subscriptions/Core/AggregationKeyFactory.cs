using System.Globalization;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Core;

/// <summary>V1 aggregation key policy.</summary>
public sealed class AggregationKeyFactory : IAggregationKeyFactory
{
    /// <inheritdoc />
    public string Create(ResolvedMedia media, DateTimeOffset eventTime, TimeSpan batchWindow)
    {
        ArgumentNullException.ThrowIfNull(media);
        if (media.Kind == SupportedMediaKind.Movie)
        {
            return $"item:{media.ItemId:D}";
        }

        if (media.SeriesId is null)
        {
            throw new InvalidOperationException("An episode requires a SeriesId before aggregation.");
        }

        if (batchWindow <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(batchWindow));
        }

        var window = eventTime.ToUnixTimeSeconds() / Convert.ToInt64(batchWindow.TotalSeconds);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"series:{media.SeriesId.Value:D}:window:{window}");
    }
}
