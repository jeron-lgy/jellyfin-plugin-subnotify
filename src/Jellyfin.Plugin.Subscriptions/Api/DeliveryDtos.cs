using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Api;

/// <summary>A nonsecret delivery history row for the current user.</summary>
public sealed record DeliveryHistoryResponse(
    Guid Id,
    string ChannelName,
    string Provider,
    DeliveryStatus Status,
    int AttemptCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SentAt,
    DateTimeOffset? NextAttemptAt,
    string? ErrorCode,
    IReadOnlyList<Guid> MatchedSubscriptionIds,
    bool CanRetry);
