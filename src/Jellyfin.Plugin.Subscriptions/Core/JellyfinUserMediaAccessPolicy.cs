using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Core;

/// <summary>
/// Enforces subscription target and scope invariants before delegating visibility checks to Jellyfin.
/// </summary>
public sealed class JellyfinUserMediaAccessPolicy : IUserMediaAccessPolicy
{
    private readonly IJellyfinMediaAccessQuery _query;

    /// <summary>Initializes the policy.</summary>
    public JellyfinUserMediaAccessPolicy(IJellyfinMediaAccessQuery query)
    {
        _query = query;
    }

    /// <inheritdoc />
    public bool IsReady => true;

    /// <inheritdoc />
    public Task<AccessDecision> CanCreateSubscriptionAsync(
        Guid userId,
        SubscriptionTargetType targetType,
        string targetId,
        SubscriptionScopeType scopeType,
        Guid? scopeLibraryId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!_query.UserExists(userId))
        {
            return Task.FromResult(AccessDecision.Denied("user_not_found"));
        }

        var scopeDecision = ValidateScope(userId, scopeType, scopeLibraryId);
        if (!scopeDecision.Allowed)
        {
            return Task.FromResult(scopeDecision);
        }

        var normalizedTargetId = targetId.Trim();
        var decision = targetType switch
        {
            SubscriptionTargetType.Library => CanSubscribeToLibrary(
                userId,
                normalizedTargetId,
                scopeType,
                scopeLibraryId),
            SubscriptionTargetType.Actor => CanSubscribeToActor(userId, normalizedTargetId, scopeLibraryId),
            SubscriptionTargetType.Tag => CanSubscribeToTag(userId, normalizedTargetId, scopeLibraryId),
            _ => AccessDecision.Denied("target_type_invalid")
        };

        return Task.FromResult(decision);
    }

    /// <inheritdoc />
    public Task<AccessDecision> CanDeliverAsync(
        Guid userId,
        Guid itemId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(
            _query.CanAccessItem(userId, itemId)
                ? AccessDecision.Granted()
                : AccessDecision.Denied("item_not_accessible"));
    }

    private AccessDecision ValidateScope(
        Guid userId,
        SubscriptionScopeType scopeType,
        Guid? scopeLibraryId)
    {
        return scopeType switch
        {
            SubscriptionScopeType.Library when !scopeLibraryId.HasValue =>
                AccessDecision.Denied("scope_library_required"),
            SubscriptionScopeType.Library when !_query.CanAccessLibrary(userId, scopeLibraryId!.Value) =>
                AccessDecision.Denied("scope_library_not_accessible"),
            SubscriptionScopeType.Library => AccessDecision.Granted(),
            SubscriptionScopeType.AllAuthorizedLibraries when scopeLibraryId.HasValue =>
                AccessDecision.Denied("scope_library_must_be_empty"),
            SubscriptionScopeType.AllAuthorizedLibraries => AccessDecision.Granted(),
            _ => AccessDecision.Denied("scope_type_invalid")
        };
    }

    private AccessDecision CanSubscribeToLibrary(
        Guid userId,
        string targetId,
        SubscriptionScopeType scopeType,
        Guid? scopeLibraryId)
    {
        if (!Guid.TryParse(targetId, out var libraryId))
        {
            return AccessDecision.Denied("library_id_invalid");
        }

        if (scopeType != SubscriptionScopeType.Library || scopeLibraryId != libraryId)
        {
            return AccessDecision.Denied("library_scope_mismatch");
        }

        return _query.CanAccessLibrary(userId, libraryId)
            ? AccessDecision.Granted()
            : AccessDecision.Denied("library_not_accessible");
    }

    private AccessDecision CanSubscribeToActor(Guid userId, string targetId, Guid? scopeLibraryId)
    {
        if (!Guid.TryParse(targetId, out var actorId))
        {
            return AccessDecision.Denied("actor_id_invalid");
        }

        return _query.HasAccessibleActorMedia(userId, actorId, scopeLibraryId)
            ? AccessDecision.Granted()
            : AccessDecision.Denied("actor_not_accessible_in_scope");
    }

    private AccessDecision CanSubscribeToTag(Guid userId, string targetId, Guid? scopeLibraryId)
    {
        if (string.IsNullOrWhiteSpace(targetId))
        {
            return AccessDecision.Denied("tag_empty");
        }

        return _query.HasAccessibleTaggedMedia(userId, targetId, scopeLibraryId)
            ? AccessDecision.Granted()
            : AccessDecision.Denied("tag_not_accessible_in_scope");
    }
}
