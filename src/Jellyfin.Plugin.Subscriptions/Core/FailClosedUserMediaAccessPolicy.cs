using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Core;

/// <summary>
/// Blocks writes and delivery until the target Jellyfin access API is integrated and tested.
/// This is intentionally safer than an allow-all scaffold.
/// </summary>
public sealed class FailClosedUserMediaAccessPolicy : IUserMediaAccessPolicy
{
    /// <inheritdoc />
    public bool IsReady => false;

    /// <inheritdoc />
    public Task<AccessDecision> CanCreateSubscriptionAsync(
        Guid userId,
        SubscriptionTargetType targetType,
        string targetId,
        SubscriptionScopeType scopeType,
        Guid? scopeLibraryId,
        CancellationToken cancellationToken)
        => Task.FromResult(AccessDecision.Denied("media_access_adapter_pending"));

    /// <inheritdoc />
    public Task<AccessDecision> CanDeliverAsync(Guid userId, Guid itemId, CancellationToken cancellationToken)
        => Task.FromResult(AccessDecision.Denied("media_access_adapter_pending"));
}
