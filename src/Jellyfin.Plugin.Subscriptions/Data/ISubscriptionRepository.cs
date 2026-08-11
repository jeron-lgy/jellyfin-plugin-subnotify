using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Data;

/// <summary>Persists user-owned subscription rules.</summary>
public interface ISubscriptionRepository
{
    /// <summary>Lists only subscriptions owned by a user.</summary>
    Task<IReadOnlyList<Subscription>> ListAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Lists all enabled subscriptions for the internal event pipeline.</summary>
    Task<IReadOnlyList<Subscription>> ListEnabledAsync(CancellationToken cancellationToken);

    /// <summary>Lists enabled subscriptions whose target and scope can match the resolved media.</summary>
    Task<IReadOnlyList<Subscription>> ListCandidatesAsync(
        ResolvedMedia media,
        CancellationToken cancellationToken);

    /// <summary>Gets a batch of user-owned subscriptions.</summary>
    Task<IReadOnlyList<Subscription>> ListByIdsAsync(
        Guid userId,
        IReadOnlyCollection<Guid> subscriptionIds,
        CancellationToken cancellationToken);

    /// <summary>Counts subscriptions owned by a user.</summary>
    Task<int> CountAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Gets one subscription only when it belongs to the supplied user.</summary>
    Task<Subscription?> GetAsync(Guid userId, Guid subscriptionId, CancellationToken cancellationToken);

    /// <summary>Creates a subscription.</summary>
    Task<Subscription> CreateAsync(Subscription subscription, CancellationToken cancellationToken);

    /// <summary>Updates mutable fields only when the subscription belongs to the supplied user.</summary>
    Task<bool> UpdateAsync(Guid userId, Subscription subscription, CancellationToken cancellationToken);

    /// <summary>Deletes a subscription only when it belongs to the supplied user.</summary>
    Task<bool> DeleteAsync(Guid userId, Guid subscriptionId, CancellationToken cancellationToken);

    /// <summary>Gets explicit channel overrides for a user-owned subscription.</summary>
    Task<IReadOnlyList<Guid>> GetChannelOverridesAsync(
        Guid userId,
        Guid subscriptionId,
        CancellationToken cancellationToken);

    /// <summary>Gets channel overrides for multiple user-owned subscriptions in one query.</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<Guid>>> GetChannelOverridesBySubscriptionIdsAsync(
        Guid userId,
        IReadOnlyCollection<Guid> subscriptionIds,
        CancellationToken cancellationToken);

    /// <summary>
    /// Atomically replaces explicit channel overrides after verifying that the subscription and every
    /// channel belong to the same user. An empty collection restores the user's default channel set.
    /// </summary>
    Task<bool> SetChannelOverridesAsync(
        Guid userId,
        Guid subscriptionId,
        IReadOnlyCollection<Guid> channelIds,
        CancellationToken cancellationToken);

    /// <summary>
    /// Adds a current-user channel to every current-user subscription without removing existing explicit routes.
    /// Subscriptions that currently use defaults first snapshot their enabled default channels so their effective
    /// delivery routes are preserved when the new explicit channel is added. Returns null when the channel is not
    /// owned by the current user.
    /// </summary>
    Task<int?> AddChannelToAllAsync(
        Guid userId,
        Guid channelId,
        CancellationToken cancellationToken);
}
