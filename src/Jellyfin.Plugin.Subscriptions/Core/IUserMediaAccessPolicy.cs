using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Core;

/// <summary>Isolates Jellyfin-version-specific media authorization checks.</summary>
public interface IUserMediaAccessPolicy
{
    /// <summary>Gets a value indicating whether the target-version adapter is ready for write operations.</summary>
    bool IsReady { get; }

    /// <summary>Checks whether a user may create a target and scope combination.</summary>
    Task<AccessDecision> CanCreateSubscriptionAsync(
        Guid userId,
        SubscriptionTargetType targetType,
        string targetId,
        SubscriptionScopeType scopeType,
        Guid? scopeLibraryId,
        CancellationToken cancellationToken);

    /// <summary>Checks authorization again immediately before delivery.</summary>
    Task<AccessDecision> CanDeliverAsync(Guid userId, Guid itemId, CancellationToken cancellationToken);
}

/// <summary>An authorization result with a safe diagnostic code.</summary>
public sealed record AccessDecision(bool Allowed, string Code)
{
    /// <summary>Creates an allowed decision.</summary>
    public static AccessDecision Granted() => new(true, "allowed");

    /// <summary>Creates a denied decision.</summary>
    public static AccessDecision Denied(string code) => new(false, code);
}
