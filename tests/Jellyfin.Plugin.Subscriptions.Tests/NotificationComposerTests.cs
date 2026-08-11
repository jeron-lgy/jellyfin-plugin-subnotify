using Jellyfin.Plugin.Subscriptions.Core;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class NotificationComposerTests
{
    [Fact]
    public void CustomSourceName_IsNormalizedAndUsedInTheTitle()
    {
        var media = TestData.Movie();
        var result = new NotificationComposer().Compose(
            CreateLogical(media, TestData.Subscription(SubscriptionTargetType.Actor, "actor-1")),
            PrivacyLevel.Private,
            "  我的   影院  ");

        Assert.Equal("我的 影院 演员订阅", result.Title);
    }

    [Fact]
    public void Standard_UsesOnlyTitleActorsAndDetailsLink()
    {
        var media = TestData.Movie();
        var result = new NotificationComposer().Compose(
            CreateLogical(media, TestData.Subscription(
                SubscriptionTargetType.Actor,
                "actor-1",
                targetName: "Sensitive Actor")),
            PrivacyLevel.Full);

        Assert.Equal("Jellyfin 演员订阅", result.Title);
        Assert.Equal("Sensitive Actor上架了《Sensitive Movie Title》", result.Body);
        Assert.DoesNotContain("原名：", result.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("年份：", result.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("媒体库：", result.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("标签：", result.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("简介：", result.Body, StringComparison.Ordinal);
        Assert.Null(result.ImageUrl);
        Assert.Equal(media.DetailsUrl, result.ActionUrl);
    }

    [Fact]
    public void Standard_OmitsActorLineWhenScrapedActorsAreMissing()
    {
        var media = TestData.Movie() with
        {
            OriginalTitle = null,
            ProductionYear = null,
            Overview = null,
            CommunityRating = null,
            RunTimeTicks = null,
            ActorNames = new HashSet<string>(),
            Genres = new HashSet<string>(),
            Tags = new HashSet<string>()
        };

        var result = new NotificationComposer().Compose(
            CreateLogical(media, TestData.Subscription(
                SubscriptionTargetType.Library,
                TestData.LibraryId.ToString("D"),
                targetName: "Private Library")),
            PrivacyLevel.Full);

        Assert.Equal("Private Library 媒体库新增了《Sensitive Movie Title》", result.Body);
        Assert.DoesNotContain("演员：", result.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void Episode_UsesSeriesSeasonAndEpisodeInStandardNotification()
    {
        var media = TestData.Movie() with
        {
            Kind = SupportedMediaKind.Episode,
            Title = "The Episode",
            SeriesId = Guid.NewGuid(),
            SeriesName = "The Series",
            SeasonNumber = 2,
            EpisodeNumber = 7
        };
        var logical = CreateLogical(
            media,
            TestData.Subscription(SubscriptionTargetType.Actor, "actor-1", targetName: "Sensitive Actor"));

        var full = new NotificationComposer().Compose(logical, PrivacyLevel.Full);

        Assert.Equal("Jellyfin 演员订阅", full.Title);
        Assert.Equal("Sensitive Actor上架了《The Series · S02E07 · The Episode》", full.Body);
    }

    [Fact]
    public void HighlyPrivate_RemovesAllSensitiveMediaFields()
    {
        var media = TestData.Movie();
        var match = TestData.Subscription(SubscriptionTargetType.Actor, "actor-1", targetName: "Sensitive Actor");
        var logical = CreateLogical(media, match);

        var result = new NotificationComposer().Compose(logical, PrivacyLevel.HighlyPrivate);

        Assert.Equal("Jellyfin 演员订阅", result.Title);
        Assert.Equal("你订阅的演员有新内容上架", result.Body);
        Assert.Null(result.ImageUrl);
        Assert.Null(result.ActionUrl);
        Assert.DoesNotContain(media.Title, result.Title + result.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(media.LibraryName, result.Title + result.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(match.TargetName, result.Title + result.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(media.Overview!, result.Title + result.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(media.ActorNames.Single(), result.Title + result.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void Private_UsesTheSameGenericPrivacyNotification()
    {
        var media = TestData.Movie();
        var match = TestData.Subscription(SubscriptionTargetType.Tag, "4k", targetName: "Sensitive Tag");
        var logical = CreateLogical(media, match);

        var result = new NotificationComposer().Compose(logical, PrivacyLevel.Private);

        Assert.Null(result.ImageUrl);
        Assert.Null(result.ActionUrl);
        Assert.Equal("Jellyfin 标签订阅", result.Title);
        Assert.Equal("你订阅的标签有新内容", result.Body);
        Assert.DoesNotContain(media.Title, result.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(match.TargetName, result.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(media.LibraryName, result.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(media.Overview!, result.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(media.ActorNames.Single(), result.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(media.Tags.Single(), result.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void Standard_UsesActorThenTagThenLibraryPriorityWithoutDuplicateMessages()
    {
        var media = TestData.Movie();
        var matches = new[]
        {
            TestData.Subscription(SubscriptionTargetType.Actor, "actor-1"),
            TestData.Subscription(SubscriptionTargetType.Library, TestData.LibraryId.ToString("D")) with { Id = Guid.NewGuid() },
            TestData.Subscription(SubscriptionTargetType.Tag, "4K") with { Id = Guid.NewGuid() }
        };
        var logical = new LogicalNotification
        {
            UserId = TestData.UserId,
            AggregateKey = $"item:{media.ItemId:D}",
            Media = media,
            MatchedSubscriptions = matches
        };

        var result = new NotificationComposer().Compose(logical, PrivacyLevel.Full);

        Assert.Equal("Jellyfin 演员订阅", result.Title);
        Assert.Equal("actor-1上架了《Sensitive Movie Title》", result.Body);
        Assert.DoesNotContain("媒体库", result.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("标签", result.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void Standard_TagTemplateIncludesMatchedTagTitleAndScrapedActors()
    {
        var media = TestData.Movie();
        var result = new NotificationComposer().Compose(
            CreateLogical(media, TestData.Subscription(SubscriptionTargetType.Tag, "4K")),
            PrivacyLevel.Full);

        Assert.Equal("Jellyfin 标签订阅", result.Title);
        Assert.Equal("“4K”标签新增了《Sensitive Movie Title》\n演员：Sensitive Actor", result.Body);
    }

    [Fact]
    public void Standard_LibraryTemplateIncludesLibraryTitleAndScrapedActors()
    {
        var media = TestData.Movie();
        var result = new NotificationComposer().Compose(
            CreateLogical(media, TestData.Subscription(
                SubscriptionTargetType.Library,
                TestData.LibraryId.ToString("D"),
                targetName: "My Library")),
            PrivacyLevel.Full);

        Assert.Equal("Jellyfin 媒体库订阅", result.Title);
        Assert.Equal("My Library 媒体库新增了《Sensitive Movie Title》\n演员：Sensitive Actor", result.Body);
    }

    private static LogicalNotification CreateLogical(ResolvedMedia media, Subscription match) => new()
    {
        UserId = TestData.UserId,
        AggregateKey = $"item:{media.ItemId:D}",
        Media = media,
        MatchedSubscriptions = [match]
    };
}
