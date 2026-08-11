using Jellyfin.Plugin.Subscriptions.Core;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class JellyfinUserMediaAccessPolicyTests
{
    [Fact]
    public void IsReady_IsTrueForVerifiedAdapter()
    {
        var policy = new JellyfinUserMediaAccessPolicy(new FakeAccessQuery());

        Assert.True(policy.IsReady);
    }

    [Fact]
    public async Task CanCreate_DeniesUnknownUser()
    {
        var query = new FakeAccessQuery { UserExistsResult = false };
        var policy = new JellyfinUserMediaAccessPolicy(query);

        var result = await policy.CanCreateSubscriptionAsync(
            TestData.UserId,
            SubscriptionTargetType.Tag,
            "4K",
            SubscriptionScopeType.AllAuthorizedLibraries,
            null,
            CancellationToken.None);

        Assert.False(result.Allowed);
        Assert.Equal("user_not_found", result.Code);
    }

    [Fact]
    public async Task CanCreate_DeniesInaccessibleScopeBeforeLookingUpTarget()
    {
        var query = new FakeAccessQuery { CanAccessLibraryResult = false };
        var policy = new JellyfinUserMediaAccessPolicy(query);

        var result = await policy.CanCreateSubscriptionAsync(
            TestData.UserId,
            SubscriptionTargetType.Tag,
            "4K",
            SubscriptionScopeType.Library,
            TestData.LibraryId,
            CancellationToken.None);

        Assert.False(result.Allowed);
        Assert.Equal("scope_library_not_accessible", result.Code);
        Assert.Equal(0, query.TagMediaQueryCount);
    }

    [Fact]
    public async Task CanCreate_LibraryRequiresItsOwnLibraryScope()
    {
        var query = new FakeAccessQuery();
        var policy = new JellyfinUserMediaAccessPolicy(query);

        var result = await policy.CanCreateSubscriptionAsync(
            TestData.UserId,
            SubscriptionTargetType.Library,
            TestData.LibraryId.ToString("D"),
            SubscriptionScopeType.AllAuthorizedLibraries,
            null,
            CancellationToken.None);

        Assert.False(result.Allowed);
        Assert.Equal("library_scope_mismatch", result.Code);
    }

    [Fact]
    public async Task CanCreate_AllowsAccessibleLibraryWithMatchingScope()
    {
        var query = new FakeAccessQuery();
        var policy = new JellyfinUserMediaAccessPolicy(query);

        var result = await policy.CanCreateSubscriptionAsync(
            TestData.UserId,
            SubscriptionTargetType.Library,
            TestData.LibraryId.ToString("N"),
            SubscriptionScopeType.Library,
            TestData.LibraryId,
            CancellationToken.None);

        Assert.True(result.Allowed);
    }

    [Fact]
    public async Task CanCreate_DeniesActorWithoutAccessibleMediaInScope()
    {
        var query = new FakeAccessQuery { HasActorMediaResult = false };
        var policy = new JellyfinUserMediaAccessPolicy(query);

        var result = await policy.CanCreateSubscriptionAsync(
            TestData.UserId,
            SubscriptionTargetType.Actor,
            TestData.ActorGuid.ToString("N"),
            SubscriptionScopeType.Library,
            TestData.LibraryId,
            CancellationToken.None);

        Assert.False(result.Allowed);
        Assert.Equal("actor_not_accessible_in_scope", result.Code);
        Assert.Equal(TestData.LibraryId, query.LastMediaLibraryId);
    }

    [Fact]
    public async Task CanCreate_AllowsTagFoundAcrossAuthorizedLibraries()
    {
        var query = new FakeAccessQuery();
        var policy = new JellyfinUserMediaAccessPolicy(query);

        var result = await policy.CanCreateSubscriptionAsync(
            TestData.UserId,
            SubscriptionTargetType.Tag,
            "4K",
            SubscriptionScopeType.AllAuthorizedLibraries,
            null,
            CancellationToken.None);

        Assert.True(result.Allowed);
        Assert.Null(query.LastMediaLibraryId);
    }

    [Fact]
    public async Task CanDeliver_RechecksCurrentItemVisibility()
    {
        var query = new FakeAccessQuery { CanAccessItemResult = false };
        var policy = new JellyfinUserMediaAccessPolicy(query);

        var result = await policy.CanDeliverAsync(
            TestData.UserId,
            TestData.ItemId,
            CancellationToken.None);

        Assert.False(result.Allowed);
        Assert.Equal("item_not_accessible", result.Code);
        Assert.Equal(TestData.ItemId, query.LastItemId);
    }

    private sealed class FakeAccessQuery : IJellyfinMediaAccessQuery
    {
        public bool UserExistsResult { get; init; } = true;

        public bool CanAccessLibraryResult { get; init; } = true;

        public bool HasActorMediaResult { get; init; } = true;

        public bool HasTaggedMediaResult { get; init; } = true;

        public bool CanAccessItemResult { get; init; } = true;

        public int TagMediaQueryCount { get; private set; }

        public Guid? LastMediaLibraryId { get; private set; }

        public Guid? LastItemId { get; private set; }

        public bool UserExists(Guid userId) => UserExistsResult;

        public bool CanAccessLibrary(Guid userId, Guid libraryId) => CanAccessLibraryResult;

        public bool HasAccessibleActorMedia(Guid userId, Guid actorId, Guid? libraryId)
        {
            LastMediaLibraryId = libraryId;
            return HasActorMediaResult;
        }

        public bool HasAccessibleTaggedMedia(Guid userId, string tag, Guid? libraryId)
        {
            TagMediaQueryCount++;
            LastMediaLibraryId = libraryId;
            return HasTaggedMediaResult;
        }

        public bool CanAccessItem(Guid userId, Guid itemId)
        {
            LastItemId = itemId;
            return CanAccessItemResult;
        }
    }
}
