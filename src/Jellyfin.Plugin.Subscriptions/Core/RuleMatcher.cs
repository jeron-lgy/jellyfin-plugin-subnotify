using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Core;

/// <summary>Deterministic V1 Actor, Library and Tag matching.</summary>
public sealed class RuleMatcher : IRuleMatcher
{
    /// <inheritdoc />
    public IReadOnlyList<Subscription> Match(IReadOnlyList<Subscription> subscriptions, ResolvedMedia media)
    {
        ArgumentNullException.ThrowIfNull(subscriptions);
        ArgumentNullException.ThrowIfNull(media);

        return subscriptions
            .Where(subscription => subscription.Enabled)
            .Where(subscription => ScopeMatches(subscription, media.LibraryId))
            .Where(subscription => TargetMatches(subscription, media))
            .DistinctBy(subscription => subscription.Id)
            .OrderBy(subscription => subscription.Id)
            .ToArray();
    }

    private static bool ScopeMatches(Subscription subscription, Guid libraryId)
    {
        return subscription.ScopeType == SubscriptionScopeType.AllAuthorizedLibraries
            || subscription.ScopeLibraryId == libraryId;
    }

    private static bool TargetMatches(Subscription subscription, ResolvedMedia media)
    {
        return subscription.TargetType switch
        {
            SubscriptionTargetType.Actor => media.PersonIds.Contains(subscription.TargetId)
                || ActorNameMatches(subscription.NormalizedName, media.ActorNames),
            SubscriptionTargetType.Library => Guid.TryParse(subscription.TargetId, out var id) && id == media.LibraryId,
            SubscriptionTargetType.Tag => media.Tags.Contains(subscription.TargetId),
            _ => false
        };
    }

    private static bool ActorNameMatches(string? normalizedName, IReadOnlySet<string> actorNames) =>
        !string.IsNullOrWhiteSpace(normalizedName)
        && actorNames.Any(name => string.Equals(name.Trim(), normalizedName.Trim(), StringComparison.OrdinalIgnoreCase));
}
