using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Tests;

internal static class TestData
{
    internal static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    internal static readonly Guid LibraryId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    internal static readonly Guid OtherLibraryId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    internal static readonly Guid ItemId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    internal static readonly Guid ActorGuid = Guid.Parse("55555555-5555-5555-5555-555555555555");

    internal static Subscription Subscription(
        SubscriptionTargetType targetType,
        string targetId,
        SubscriptionScopeType scopeType = SubscriptionScopeType.Library,
        Guid? scopeLibraryId = null,
        string? targetName = null)
    {
        var now = DateTimeOffset.Parse("2026-08-08T00:00:00Z");
        return new Subscription
        {
            Id = Guid.NewGuid(),
            UserId = UserId,
            TargetType = targetType,
            TargetId = targetId,
            TargetName = targetName ?? targetId,
            NormalizedName = (targetName ?? targetId).Trim().ToUpperInvariant(),
            ScopeType = scopeType,
            ScopeLibraryId = scopeType == SubscriptionScopeType.Library ? scopeLibraryId ?? LibraryId : null,
            Enabled = true,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    internal static ResolvedMedia Movie() => new()
    {
        ItemId = ItemId,
        Kind = SupportedMediaKind.Movie,
        Title = "Sensitive Movie Title",
        OriginalTitle = "Sensitive Original Title",
        ProductionYear = 2026,
        Overview = "A sensitive overview from the metadata scraper.",
        CommunityRating = 8.3F,
        RunTimeTicks = TimeSpan.FromMinutes(125).Ticks,
        LibraryId = LibraryId,
        LibraryName = "Private Library",
        PersonIds = new HashSet<string>(["actor-1"], StringComparer.OrdinalIgnoreCase),
        ActorNames = new HashSet<string>(["Sensitive Actor"], StringComparer.OrdinalIgnoreCase),
        Genres = new HashSet<string>(["Drama"], StringComparer.OrdinalIgnoreCase),
        Tags = new HashSet<string>(["4K"], StringComparer.OrdinalIgnoreCase),
        ImageUrl = new Uri("https://jellyfin.invalid/image"),
        DetailsUrl = new Uri("https://jellyfin.invalid/details")
    };
}
