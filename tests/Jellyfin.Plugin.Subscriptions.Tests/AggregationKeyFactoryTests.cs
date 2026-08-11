using Jellyfin.Plugin.Subscriptions.Core;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class AggregationKeyFactoryTests
{
    [Fact]
    public void Movie_UsesItemIdentity()
    {
        var media = TestData.Movie();

        var key = new AggregationKeyFactory().Create(media, DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));

        Assert.Equal($"item:{media.ItemId:D}", key);
    }

    [Fact]
    public void EpisodesInSameSeriesWindow_ShareKey()
    {
        var seriesId = Guid.Parse("55555555-5555-5555-5555-555555555555");
        var first = Episode(Guid.Parse("66666666-6666-6666-6666-666666666666"), seriesId);
        var second = Episode(Guid.Parse("77777777-7777-7777-7777-777777777777"), seriesId);
        var eventTime = DateTimeOffset.Parse("2026-08-08T00:00:10Z");
        var factory = new AggregationKeyFactory();

        var firstKey = factory.Create(first, eventTime, TimeSpan.FromMinutes(1));
        var secondKey = factory.Create(second, eventTime.AddSeconds(20), TimeSpan.FromMinutes(1));

        Assert.Equal(firstKey, secondKey);
    }

    private static ResolvedMedia Episode(Guid itemId, Guid seriesId) => new()
    {
        ItemId = itemId,
        Kind = SupportedMediaKind.Episode,
        Title = "Episode",
        LibraryId = TestData.LibraryId,
        LibraryName = "TV",
        SeriesId = seriesId,
        SeriesName = "Series"
    };
}
