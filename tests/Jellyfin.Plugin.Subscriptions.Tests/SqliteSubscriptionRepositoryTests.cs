using Jellyfin.Plugin.Subscriptions.Data;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class SqliteSubscriptionRepositoryTests
{
    [Fact]
    public async Task AddChannelToAll_PreservesExistingAndEffectiveDefaultRoutes()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var subscriptions = new SqliteSubscriptionRepository(database);
        var channels = new SqliteNotificationChannelRepository(database);
        var defaultSubscription = TestData.Subscription(SubscriptionTargetType.Actor, TestData.ActorGuid.ToString("D"));
        var explicitSubscription = TestData.Subscription(SubscriptionTargetType.Tag, "4K") with { Id = Guid.NewGuid() };
        var defaultChannel = SqliteNotificationChannelRepositoryTests.CreateChannel() with { IsDefault = true };
        var explicitChannel = SqliteNotificationChannelRepositoryTests.CreateChannel() with
        {
            Id = Guid.NewGuid(),
            IsDefault = false
        };
        var appliedChannel = SqliteNotificationChannelRepositoryTests.CreateChannel() with
        {
            Id = Guid.NewGuid(),
            IsDefault = false
        };
        await subscriptions.CreateAsync(defaultSubscription, CancellationToken.None);
        await subscriptions.CreateAsync(explicitSubscription, CancellationToken.None);
        await channels.CreateAsync(defaultChannel, CancellationToken.None);
        await channels.CreateAsync(explicitChannel, CancellationToken.None);
        await channels.CreateAsync(appliedChannel, CancellationToken.None);
        Assert.True(await subscriptions.SetChannelOverridesAsync(
            TestData.UserId,
            explicitSubscription.Id,
            [explicitChannel.Id],
            CancellationToken.None));

        Assert.Equal(2, await subscriptions.AddChannelToAllAsync(
            TestData.UserId,
            appliedChannel.Id,
            CancellationToken.None));
        Assert.Equal(
            new[] { appliedChannel.Id, defaultChannel.Id }.Order(),
            (await subscriptions.GetChannelOverridesAsync(
                TestData.UserId,
                defaultSubscription.Id,
                CancellationToken.None)).Order());
        Assert.Equal(
            new[] { appliedChannel.Id, explicitChannel.Id }.Order(),
            (await subscriptions.GetChannelOverridesAsync(
                TestData.UserId,
                explicitSubscription.Id,
                CancellationToken.None)).Order());
        Assert.Equal(0, await subscriptions.AddChannelToAllAsync(
            TestData.UserId,
            appliedChannel.Id,
            CancellationToken.None));
    }

    [Fact]
    public async Task AddChannelToAll_RejectsAnotherUsersChannelWithoutChangingRoutes()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var subscriptions = new SqliteSubscriptionRepository(database);
        var channels = new SqliteNotificationChannelRepository(database);
        var subscription = TestData.Subscription(SubscriptionTargetType.Tag, "Drama");
        var otherUserChannel = SqliteNotificationChannelRepositoryTests.CreateChannel() with
        {
            Id = Guid.NewGuid(),
            UserId = Guid.NewGuid()
        };
        await subscriptions.CreateAsync(subscription, CancellationToken.None);
        await channels.CreateAsync(otherUserChannel, CancellationToken.None);

        Assert.Null(await subscriptions.AddChannelToAllAsync(
            TestData.UserId,
            otherUserChannel.Id,
            CancellationToken.None));
        Assert.Empty(await subscriptions.GetChannelOverridesAsync(
            TestData.UserId,
            subscription.Id,
            CancellationToken.None));
    }

    [Fact]
    public async Task ChannelOverrides_RequireSameUserAndReplaceAtomically()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var subscriptionRepository = new SqliteSubscriptionRepository(database);
        var channelRepository = new SqliteNotificationChannelRepository(database);
        var subscription = TestData.Subscription(SubscriptionTargetType.Tag, "4K");
        var ownedChannel = SqliteNotificationChannelRepositoryTests.CreateChannel();
        var otherUserChannel = SqliteNotificationChannelRepositoryTests.CreateChannel() with
        {
            Id = Guid.NewGuid(),
            UserId = Guid.NewGuid()
        };
        await subscriptionRepository.CreateAsync(subscription, CancellationToken.None);
        await channelRepository.CreateAsync(ownedChannel, CancellationToken.None);
        await channelRepository.CreateAsync(otherUserChannel, CancellationToken.None);

        Assert.True(await subscriptionRepository.SetChannelOverridesAsync(
            TestData.UserId,
            subscription.Id,
            [ownedChannel.Id, ownedChannel.Id],
            CancellationToken.None));
        Assert.Equal(
            [ownedChannel.Id],
            await subscriptionRepository.GetChannelOverridesAsync(
                TestData.UserId,
                subscription.Id,
                CancellationToken.None));

        Assert.False(await subscriptionRepository.SetChannelOverridesAsync(
            TestData.UserId,
            subscription.Id,
            [otherUserChannel.Id],
            CancellationToken.None));
        Assert.Equal(
            [ownedChannel.Id],
            await subscriptionRepository.GetChannelOverridesAsync(
                TestData.UserId,
                subscription.Id,
                CancellationToken.None));

        Assert.True(await subscriptionRepository.SetChannelOverridesAsync(
            TestData.UserId,
            subscription.Id,
            [],
            CancellationToken.None));
        Assert.Empty(await subscriptionRepository.GetChannelOverridesAsync(
            TestData.UserId,
            subscription.Id,
            CancellationToken.None));

        var batched = await subscriptionRepository.GetChannelOverridesBySubscriptionIdsAsync(
            TestData.UserId,
            [subscription.Id],
            CancellationToken.None);
        Assert.Empty(batched[subscription.Id]);
    }

    [Fact]
    public async Task Get_ReturnsOnlyUserOwnedSubscription()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var repository = new SqliteSubscriptionRepository(database);
        var subscription = TestData.Subscription(SubscriptionTargetType.Actor, TestData.ActorGuid.ToString("N"));
        await repository.CreateAsync(subscription, CancellationToken.None);

        Assert.NotNull(await repository.GetAsync(TestData.UserId, subscription.Id, CancellationToken.None));
        Assert.Null(await repository.GetAsync(Guid.NewGuid(), subscription.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Update_ChangesOnlyMutableFieldsForOwner()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var repository = new SqliteSubscriptionRepository(database);
        var subscription = TestData.Subscription(SubscriptionTargetType.Actor, TestData.ActorGuid.ToString("D"));
        await repository.CreateAsync(subscription, CancellationToken.None);
        var updated = subscription with
        {
            ScopeType = SubscriptionScopeType.AllAuthorizedLibraries,
            ScopeLibraryId = null,
            Enabled = false,
            UpdatedAt = subscription.UpdatedAt.AddMinutes(1)
        };

        Assert.False(await repository.UpdateAsync(Guid.NewGuid(), updated, CancellationToken.None));
        Assert.True(await repository.UpdateAsync(TestData.UserId, updated, CancellationToken.None));

        var stored = Assert.IsType<Subscription>(await repository.GetAsync(TestData.UserId, subscription.Id, CancellationToken.None));
        Assert.Equal(SubscriptionScopeType.AllAuthorizedLibraries, stored.ScopeType);
        Assert.Null(stored.ScopeLibraryId);
        Assert.False(stored.Enabled);
        Assert.Equal(subscription.TargetId, stored.TargetId);
        Assert.Equal(updated.UpdatedAt, stored.UpdatedAt);
    }

    [Fact]
    public async Task ListCandidates_FiltersByTargetAndLibraryScope()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var repository = new SqliteSubscriptionRepository(database);
        var actor = TestData.Subscription(SubscriptionTargetType.Actor, "ACTOR-1");
        var actorByName = TestData.Subscription(
            SubscriptionTargetType.Actor,
            "different-person-page-id",
            targetName: "sensitive actor") with
        {
            Id = Guid.NewGuid()
        };
        var tag = TestData.Subscription(SubscriptionTargetType.Tag, "4k") with { Id = Guid.NewGuid() };
        var library = TestData.Subscription(SubscriptionTargetType.Library, TestData.LibraryId.ToString("D")) with { Id = Guid.NewGuid() };
        var wrongTag = TestData.Subscription(SubscriptionTargetType.Tag, "HDR") with { Id = Guid.NewGuid() };
        var wrongScope = TestData.Subscription(SubscriptionTargetType.Tag, "4K") with
        {
            Id = Guid.NewGuid(),
            ScopeLibraryId = Guid.NewGuid()
        };
        foreach (var subscription in new[] { actor, actorByName, tag, library, wrongTag, wrongScope })
        {
            await repository.CreateAsync(subscription, CancellationToken.None);
        }

        var candidates = await repository.ListCandidatesAsync(TestData.Movie(), CancellationToken.None);

        Assert.Equal(4, candidates.Count);
        Assert.Contains(candidates, item => item.Id == actor.Id);
        Assert.Contains(candidates, item => item.Id == actorByName.Id);
        Assert.Contains(candidates, item => item.Id == tag.Id);
        Assert.Contains(candidates, item => item.Id == library.Id);
        Assert.DoesNotContain(candidates, item => item.Id == wrongTag.Id || item.Id == wrongScope.Id);

        var byIds = await repository.ListByIdsAsync(
            TestData.UserId,
            [actor.Id, tag.Id, Guid.NewGuid()],
            CancellationToken.None);
        Assert.Equal(2, byIds.Count);
    }
}
