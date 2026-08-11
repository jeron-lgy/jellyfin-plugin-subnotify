using Jellyfin.Plugin.Subscriptions.Core;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class RuleMatcherTests
{
    [Fact]
    public void Match_AggregatesActorLibraryAndTagReasons()
    {
        var media = TestData.Movie();
        var subscriptions = new[]
        {
            TestData.Subscription(SubscriptionTargetType.Actor, "actor-1"),
            TestData.Subscription(SubscriptionTargetType.Library, TestData.LibraryId.ToString("D")),
            TestData.Subscription(SubscriptionTargetType.Tag, "4k")
        };

        var result = new RuleMatcher().Match(subscriptions, media);

        Assert.Equal(3, result.Count);
    }

    [Fact]
    public void Match_DoesNotLeakAcrossDefaultLibraryScope()
    {
        var subscription = TestData.Subscription(
            SubscriptionTargetType.Actor,
            "actor-1",
            scopeLibraryId: TestData.OtherLibraryId);

        var result = new RuleMatcher().Match([subscription], TestData.Movie());

        Assert.Empty(result);
    }

    [Fact]
    public void Match_TagIsExactAndCaseInsensitive()
    {
        var exact = TestData.Subscription(SubscriptionTargetType.Tag, "4k");
        var partial = TestData.Subscription(SubscriptionTargetType.Tag, "4");

        var result = new RuleMatcher().Match([exact, partial], TestData.Movie());

        Assert.Single(result);
        Assert.Equal(exact.Id, result[0].Id);
    }

    [Fact]
    public void Match_ActorFallsBackToNormalizedNameWhenJellyfinPersonIdsDiffer()
    {
        var subscription = TestData.Subscription(
            SubscriptionTargetType.Actor,
            "person-page-id",
            targetName: "sensitive actor");

        var result = new RuleMatcher().Match([subscription], TestData.Movie());

        Assert.Single(result);
        Assert.Equal(subscription.Id, result[0].Id);
    }
}
