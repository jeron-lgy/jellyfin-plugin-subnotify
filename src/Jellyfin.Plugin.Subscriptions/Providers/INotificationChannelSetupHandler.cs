using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Providers;

/// <summary>Handles a provider-owned interactive channel setup flow without changing delivery semantics.</summary>
public interface INotificationChannelSetupHandler
{
    /// <summary>Gets the stable provider key.</summary>
    string ProviderKey { get; }

    /// <summary>Starts one current-user setup session.</summary>
    Task<NotificationChannelSetupSession> BeginAsync(
        Guid userId,
        NotificationChannelSetupOptions options,
        CancellationToken cancellationToken);

    /// <summary>Polls a current-user setup session.</summary>
    Task<NotificationChannelSetupPollResult?> PollAsync(
        Guid userId,
        Guid sessionId,
        CancellationToken cancellationToken);

    /// <summary>Cancels a current-user setup session without racing an in-flight poll.</summary>
    Task<bool> CancelAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken);
}

/// <summary>User-selected channel settings captured before an external pairing completes.</summary>
public sealed record NotificationChannelSetupOptions(
    string Name,
    string NotificationSourceName,
    PrivacyLevel PrivacyLevel,
    bool IsDefault);

/// <summary>A newly created external setup session.</summary>
public sealed record NotificationChannelSetupSession(
    Guid Id,
    Uri QrCodeUrl,
    DateTimeOffset ExpiresAt,
    int PollAfterSeconds);

/// <summary>Safe setup progress returned to a user.</summary>
public sealed record NotificationChannelSetupPollResult(
    string Status,
    int PollAfterSeconds,
    Guid? ChannelId = null,
    string? TestErrorCode = null);
