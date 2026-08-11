using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using Jellyfin.Plugin.Subscriptions.Core;
using Jellyfin.Plugin.Subscriptions.Data;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Providers;

/// <summary>Binds a WxPusher UID to the currently authenticated Jellyfin user through a parameter QR code.</summary>
public sealed class WxPusherChannelSetupHandler : INotificationChannelSetupHandler
{
    private const int PairingLifetimeSeconds = 600;
    private const int PollIntervalSeconds = 10;
    private static readonly TimeSpan ExpiredRetention = TimeSpan.FromMinutes(5);
    private readonly ConcurrentDictionary<Guid, PairingState> _sessions = new();
    private readonly IWxPusherIntegrationService _integrationService;
    private readonly IWxPusherApiClient _apiClient;
    private readonly INotificationChannelRepository _channelRepository;
    private readonly IChannelConfigProtector _channelConfigProtector;
    private readonly INotificationProviderCatalog _providerCatalog;
    private readonly TimeProvider _timeProvider;

    /// <summary>Initializes the handler.</summary>
    public WxPusherChannelSetupHandler(
        IWxPusherIntegrationService integrationService,
        IWxPusherApiClient apiClient,
        INotificationChannelRepository channelRepository,
        IChannelConfigProtector channelConfigProtector,
        INotificationProviderCatalog providerCatalog,
        TimeProvider timeProvider)
    {
        _integrationService = integrationService;
        _apiClient = apiClient;
        _channelRepository = channelRepository;
        _channelConfigProtector = channelConfigProtector;
        _providerCatalog = providerCatalog;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public string ProviderKey => WxPusherIntegrationService.ProviderKey;

    /// <inheritdoc />
    public async Task<NotificationChannelSetupSession> BeginAsync(
        Guid userId,
        NotificationChannelSetupOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        CleanupExpiredSessions();
        foreach (var existing in _sessions.Where(pair => pair.Value.UserId == userId).ToArray())
        {
            await CancelAsync(userId, existing.Key, cancellationToken).ConfigureAwait(false);
        }

        var appToken = await _integrationService.GetAppTokenAsync(cancellationToken).ConfigureAwait(false);
        if (appToken is null)
        {
            throw new NotificationProviderException("wxpusher_admin_not_configured", retryable: false);
        }

        var extra = CreateOpaqueExtra();
        var qrCode = await _apiClient.CreateQrCodeAsync(
            appToken,
            extra,
            PairingLifetimeSeconds,
            cancellationToken).ConfigureAwait(false);
        var now = _timeProvider.GetUtcNow();
        var session = new PairingState(
            Guid.NewGuid(),
            userId,
            options,
            qrCode.Code,
            qrCode.Url,
            now + TimeSpan.FromSeconds(PairingLifetimeSeconds),
            now);
        if (!_sessions.TryAdd(session.Id, session))
        {
            throw new NotificationProviderException("wxpusher_pairing_session_conflict", retryable: true);
        }

        return new NotificationChannelSetupSession(
            session.Id,
            session.QrCodeUrl,
            session.ExpiresAt,
            PollIntervalSeconds);
    }

    /// <inheritdoc />
    public async Task<NotificationChannelSetupPollResult?> PollAsync(
        Guid userId,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        CleanupExpiredSessions();
        if (!_sessions.TryGetValue(sessionId, out var session) || session.UserId != userId)
        {
            return null;
        }

        await session.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_sessions.TryGetValue(sessionId, out var currentSession)
                || !ReferenceEquals(currentSession, session))
            {
                return null;
            }

            if (session.ChannelId is not null)
            {
                return new NotificationChannelSetupPollResult(
                    "completed",
                    0,
                    session.ChannelId,
                    session.TestErrorCode);
            }

            var now = _timeProvider.GetUtcNow();
            if (now >= session.ExpiresAt)
            {
                return new NotificationChannelSetupPollResult("expired", 0);
            }

            if (now < session.NextPollAt)
            {
                return new NotificationChannelSetupPollResult(
                    "pending",
                    Math.Max(1, (int)Math.Ceiling((session.NextPollAt - now).TotalSeconds)));
            }

            session.NextPollAt = now + TimeSpan.FromSeconds(PollIntervalSeconds);
            var uid = await _apiClient.QueryScannedUidAsync(session.ExternalCode, cancellationToken).ConfigureAwait(false);
            if (uid is null)
            {
                return new NotificationChannelSetupPollResult("pending", PollIntervalSeconds);
            }

            if (await _integrationService.GetAppTokenAsync(cancellationToken).ConfigureAwait(false) is null)
            {
                throw new NotificationProviderException("wxpusher_admin_not_configured", retryable: false);
            }

            if (!_providerCatalog.TryGet(ProviderKey, out var provider) || provider is null)
            {
                throw new NotificationProviderException("provider_unavailable", retryable: false);
            }

            var providerConfiguration = new Dictionary<string, string> { ["uid"] = uid };
            var createdAt = _timeProvider.GetUtcNow();
            var channel = new NotificationChannel
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Name = session.Options.Name,
                NotificationSourceName = NotificationSource.NormalizeOrDefault(session.Options.NotificationSourceName),
                Provider = ProviderKey,
                ProtectedConfig = _channelConfigProtector.Protect(JsonSerializer.Serialize(providerConfiguration)),
                ConfigHint = provider.CreateConfigHint(providerConfiguration),
                PrivacyLevel = session.Options.PrivacyLevel,
                Enabled = true,
                IsDefault = session.Options.IsDefault,
                CreatedAt = createdAt,
                UpdatedAt = createdAt
            };
            await _channelRepository.CreateAsync(channel, cancellationToken).ConfigureAwait(false);
            session.ChannelId = channel.Id;

            try
            {
                await provider.SendAsync(
                    new ComposedNotification(
                        $"{NotificationSource.NormalizeOrDefault(session.Options.NotificationSourceName)} 通知",
                        NotificationComposer.SafeTestMessage,
                        null,
                        null),
                    providerConfiguration,
                    cancellationToken).ConfigureAwait(false);
                await _channelRepository.RecordHealthAsync(
                    userId,
                    channel.Id,
                    succeeded: true,
                    isTest: true,
                    attemptedAt: _timeProvider.GetUtcNow(),
                    errorCode: null,
                    cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            catch (NotificationProviderException exception)
            {
                session.TestErrorCode = exception.Code;
                await _channelRepository.RecordHealthAsync(
                    userId,
                    channel.Id,
                    succeeded: false,
                    isTest: true,
                    attemptedAt: _timeProvider.GetUtcNow(),
                    errorCode: exception.Code,
                    cancellationToken: cancellationToken).ConfigureAwait(false);
            }

            return new NotificationChannelSetupPollResult(
                "completed",
                0,
                channel.Id,
                session.TestErrorCode);
        }
        finally
        {
            session.Gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<bool> CancelAsync(
        Guid userId,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        if (!_sessions.TryGetValue(sessionId, out var session) || session.UserId != userId)
        {
            return false;
        }

        await session.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return session.ChannelId is null
                && _sessions.TryGetValue(sessionId, out var currentSession)
                && ReferenceEquals(currentSession, session)
                && _sessions.TryRemove(sessionId, out _);
        }
        finally
        {
            session.Gate.Release();
        }
    }

    private void CleanupExpiredSessions()
    {
        var threshold = _timeProvider.GetUtcNow() - ExpiredRetention;
        foreach (var session in _sessions.Where(pair => pair.Value.ExpiresAt < threshold).ToArray())
        {
            _sessions.TryRemove(session.Key, out _);
        }
    }

    private static string CreateOpaqueExtra() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(24))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private sealed class PairingState(
        Guid id,
        Guid userId,
        NotificationChannelSetupOptions options,
        string externalCode,
        Uri qrCodeUrl,
        DateTimeOffset expiresAt,
        DateTimeOffset nextPollAt)
    {
        internal Guid Id { get; } = id;

        internal Guid UserId { get; } = userId;

        internal NotificationChannelSetupOptions Options { get; } = options;

        internal string ExternalCode { get; } = externalCode;

        internal Uri QrCodeUrl { get; } = qrCodeUrl;

        internal DateTimeOffset ExpiresAt { get; } = expiresAt;

        internal DateTimeOffset NextPollAt { get; set; } = nextPollAt;

        internal Guid? ChannelId { get; set; }

        internal string? TestErrorCode { get; set; }

        internal SemaphoreSlim Gate { get; } = new(1, 1);
    }
}
