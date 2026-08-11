using System.Text.Json;
using Jellyfin.Plugin.Subscriptions.Configuration;
using Jellyfin.Plugin.Subscriptions.Core;
using Jellyfin.Plugin.Subscriptions.Data;
using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Providers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Subscriptions.Api;

/// <summary>Authenticated, current-user-only notification channel endpoints.</summary>
[ApiController]
[Authorize]
[Route("Subscriptions/Channels")]
[Produces("application/json")]
public sealed class NotificationChannelsController : ControllerBase
{
    private readonly INotificationChannelRepository _repository;
    private readonly ISubscriptionRepository _subscriptionRepository;
    private readonly IChannelConfigProtector _configProtector;
    private readonly INotificationProviderCatalog _providerCatalog;
    private readonly ISubscriptionConfigurationProvider _configurationProvider;
    private readonly TimeProvider _timeProvider;

    /// <summary>Initializes the controller.</summary>
    public NotificationChannelsController(
        INotificationChannelRepository repository,
        ISubscriptionRepository subscriptionRepository,
        IChannelConfigProtector configProtector,
        INotificationProviderCatalog providerCatalog,
        ISubscriptionConfigurationProvider configurationProvider,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _subscriptionRepository = subscriptionRepository;
        _configProtector = configProtector;
        _providerCatalog = providerCatalog;
        _configurationProvider = configurationProvider;
        _timeProvider = timeProvider;
    }

    /// <summary>Adds a current-user channel to every current-user subscription.</summary>
    [HttpPost("{channelId:guid}/ApplyToAllSubscriptions")]
    [ProducesResponseType<ApplyChannelToSubscriptionsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApplyChannelToSubscriptionsResponse>> ApplyToAllSubscriptions(
        Guid channelId,
        CancellationToken cancellationToken)
    {
        if (!JellyfinPrincipal.TryGetUserId(User, out var currentUserId))
        {
            return Unauthorized();
        }

        var updatedSubscriptions = await _subscriptionRepository.AddChannelToAllAsync(
            currentUserId,
            channelId,
            cancellationToken).ConfigureAwait(false);
        return updatedSubscriptions is null
            ? NotFound()
            : Ok(new ApplyChannelToSubscriptionsResponse(updatedSubscriptions.Value));
    }

    /// <summary>Lists nonsecret channels owned by the current user.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<NotificationChannelResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<NotificationChannelResponse>>> List(
        CancellationToken cancellationToken)
    {
        if (!JellyfinPrincipal.TryGetUserId(User, out var currentUserId))
        {
            return Unauthorized();
        }

        var channels = await _repository.ListAsync(currentUserId, cancellationToken).ConfigureAwait(false);
        return Ok(channels.Select(ToResponse).ToArray());
    }

    /// <summary>Creates a channel after protecting its provider configuration.</summary>
    [HttpPost]
    [ProducesResponseType<NotificationChannelResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<NotificationChannelResponse>> Create(
        [FromBody] CreateNotificationChannelRequest request,
        CancellationToken cancellationToken)
    {
        var configuration = _configurationProvider.Current;
        if (configuration is null || !configuration.Enabled)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Subscriptions are disabled");
        }

        if (!JellyfinPrincipal.TryGetUserId(User, out var currentUserId))
        {
            return Unauthorized();
        }

        if (!IsUserAllowed(currentUserId, configuration)
            || !configuration.AllowedProviders.Contains(request.Provider, StringComparer.OrdinalIgnoreCase)
            || !_providerCatalog.TryGet(request.Provider, out var provider)
            || provider is null)
        {
            return Problem(statusCode: StatusCodes.Status403Forbidden, title: "This provider is not available");
        }

        var descriptor = _providerCatalog.GetAll().FirstOrDefault(
            value => value.Key.Equals(request.Provider, StringComparison.OrdinalIgnoreCase));
        if (descriptor is not null && !descriptor.SetupKind.Equals("form", StringComparison.OrdinalIgnoreCase))
        {
            return Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "This provider requires its dedicated pairing flow");
        }

        string? validationError = null;
        var sourceNameValid = NotificationSource.TryNormalize(
            request.NotificationSourceName,
            out var notificationSourceName);
        if (string.IsNullOrWhiteSpace(request.Name)
            || !sourceNameValid
            || !Enum.IsDefined(request.PrivacyLevel)
            || !TryValidateConfiguration(provider, request.Configuration, out validationError))
        {
            return ValidationProblem(validationError ?? "Invalid channel configuration.");
        }

        var now = _timeProvider.GetUtcNow();
        var serializedConfiguration = JsonSerializer.Serialize(request.Configuration);
        var channel = new NotificationChannel
        {
            Id = Guid.NewGuid(),
            UserId = currentUserId,
            Name = request.Name.Trim(),
            NotificationSourceName = notificationSourceName,
            Provider = request.Provider.Trim().ToLowerInvariant(),
            ProtectedConfig = _configProtector.Protect(serializedConfiguration),
            ConfigHint = provider.CreateConfigHint(request.Configuration),
            PrivacyLevel = request.PrivacyLevel,
            Enabled = true,
            IsDefault = request.IsDefault,
            CreatedAt = now,
            UpdatedAt = now
        };
        await _repository.CreateAsync(channel, cancellationToken).ConfigureAwait(false);
        var response = ToResponse(channel);
        return Created($"Subscriptions/Channels/{channel.Id:D}", response);
    }

    /// <summary>Updates channel metadata and optionally replaces its protected provider configuration.</summary>
    [HttpPut("{channelId:guid}")]
    [ProducesResponseType<NotificationChannelResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<NotificationChannelResponse>> Update(
        Guid channelId,
        [FromBody] UpdateNotificationChannelRequest request,
        CancellationToken cancellationToken)
    {
        var configuration = _configurationProvider.Current;
        if (configuration is null || !configuration.Enabled)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Subscriptions are disabled");
        }

        if (!JellyfinPrincipal.TryGetUserId(User, out var currentUserId))
        {
            return Unauthorized();
        }

        var existing = await _repository.GetAsync(currentUserId, channelId, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return NotFound();
        }

        if (!_providerCatalog.TryGet(existing.Provider, out var provider) || provider is null)
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "This provider is no longer available");
        }

        var descriptor = _providerCatalog.GetAll().FirstOrDefault(
            value => value.Key.Equals(existing.Provider, StringComparison.OrdinalIgnoreCase));
        if (request.Configuration is not null
            && descriptor is not null
            && !descriptor.SetupKind.Equals("form", StringComparison.OrdinalIgnoreCase))
        {
            return Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "This provider configuration can only be changed by pairing again");
        }

        string? validationError = null;
        var sourceNameValid = NotificationSource.TryNormalize(
            request.NotificationSourceName,
            out var notificationSourceName);
        if (!IsUserAllowed(currentUserId, configuration)
            || !configuration.AllowedProviders.Contains(existing.Provider, StringComparer.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(request.Name)
            || !sourceNameValid
            || !Enum.IsDefined(request.PrivacyLevel)
            || (request.Configuration is not null
                && !TryValidateConfiguration(provider, request.Configuration, out validationError)))
        {
            return ValidationProblem(validationError ?? "Invalid channel update.");
        }

        var protectedConfig = existing.ProtectedConfig;
        var configHint = existing.ConfigHint;
        if (request.Configuration is not null)
        {
            protectedConfig = _configProtector.Protect(JsonSerializer.Serialize(request.Configuration));
            configHint = provider.CreateConfigHint(request.Configuration);
        }

        var updated = existing with
        {
            Name = request.Name.Trim(),
            NotificationSourceName = notificationSourceName,
            ProtectedConfig = protectedConfig,
            ConfigHint = configHint,
            PrivacyLevel = request.PrivacyLevel,
            Enabled = request.Enabled,
            IsDefault = request.IsDefault,
            UpdatedAt = _timeProvider.GetUtcNow()
        };
        return await _repository.UpdateAsync(currentUserId, updated, cancellationToken).ConfigureAwait(false)
            ? Ok(ToResponse(updated))
            : NotFound();
    }

    /// <summary>Sends a media-free test message using a current-user channel.</summary>
    [HttpPost("{channelId:guid}/Test")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    public async Task<IActionResult> Test(Guid channelId, CancellationToken cancellationToken)
    {
        if (!JellyfinPrincipal.TryGetUserId(User, out var currentUserId))
        {
            return Unauthorized();
        }

        var channel = await _repository.GetAsync(currentUserId, channelId, cancellationToken).ConfigureAwait(false);
        if (channel is null || !channel.Enabled || !_providerCatalog.TryGet(channel.Provider, out var provider) || provider is null)
        {
            return NotFound();
        }

        try
        {
            var providerConfiguration = JsonSerializer.Deserialize<Dictionary<string, string>>(
                _configProtector.Unprotect(channel.ProtectedConfig));
            if (providerConfiguration is null)
            {
                return Problem(statusCode: StatusCodes.Status502BadGateway, title: "Invalid channel configuration");
            }

            await provider.SendAsync(
                new ComposedNotification(
                    $"{NotificationSource.NormalizeOrDefault(channel.NotificationSourceName)} 通知",
                    NotificationComposer.SafeTestMessage,
                    null,
                    null),
                providerConfiguration,
                cancellationToken).ConfigureAwait(false);
            await _repository.RecordHealthAsync(
                currentUserId,
                channelId,
                succeeded: true,
                isTest: true,
                attemptedAt: _timeProvider.GetUtcNow(),
                errorCode: null,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            return NoContent();
        }
        catch (NotificationProviderException exception)
        {
            await _repository.RecordHealthAsync(
                currentUserId,
                channelId,
                succeeded: false,
                isTest: true,
                attemptedAt: _timeProvider.GetUtcNow(),
                errorCode: exception.Code,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            return Problem(statusCode: StatusCodes.Status502BadGateway, title: "Channel test failed", detail: exception.Code);
        }
        catch (JsonException)
        {
            await _repository.RecordHealthAsync(
                currentUserId,
                channelId,
                succeeded: false,
                isTest: true,
                attemptedAt: _timeProvider.GetUtcNow(),
                errorCode: "invalid_channel_configuration",
                cancellationToken: cancellationToken).ConfigureAwait(false);
            return Problem(statusCode: StatusCodes.Status502BadGateway, title: "Invalid channel configuration");
        }
    }

    /// <summary>Deletes a current-user channel when no delivery history references it.</summary>
    [HttpDelete("{channelId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid channelId, CancellationToken cancellationToken)
    {
        if (!JellyfinPrincipal.TryGetUserId(User, out var currentUserId))
        {
            return Unauthorized();
        }

        return await _repository.DeleteAsync(currentUserId, channelId, cancellationToken).ConfigureAwait(false)
            ? NoContent()
            : NotFound();
    }

    private static NotificationChannelResponse ToResponse(NotificationChannel channel) => new(
        channel.Id,
        channel.Name,
        channel.NotificationSourceName,
        channel.Provider,
        channel.ConfigHint,
        channel.PrivacyLevel,
        channel.Enabled,
        channel.IsDefault,
        channel.CreatedAt,
        channel.UpdatedAt,
        GetHealthStatus(channel),
        channel.LastTestAt,
        channel.LastSuccessAt,
        channel.LastFailureAt,
        channel.LastErrorCode);

    private static string GetHealthStatus(NotificationChannel channel)
    {
        if (!channel.Enabled)
        {
            return "disabled";
        }

        if (channel.LastErrorCode is not null
            && channel.LastFailureAt is not null
            && (channel.LastSuccessAt is null || channel.LastFailureAt >= channel.LastSuccessAt))
        {
            return "error";
        }

        return channel.LastSuccessAt is null ? "unknown" : "healthy";
    }

    private static bool TryValidateConfiguration(
        INotificationProvider provider,
        IReadOnlyDictionary<string, string> values,
        out string? error)
    {
        error = null;
        if (values.Count is 0 or > 20
            || values.Any(pair => pair.Key.Length is 0 or > 64 || pair.Value.Length > 16_384))
        {
            error = "Channel configuration exceeds the allowed size.";
            return false;
        }

        return provider.TryValidateConfiguration(values, out error);
    }

    private static bool IsUserAllowed(Guid userId, SubscriptionRuntimeOptions configuration) =>
        configuration.AllowAllAuthorizedUsers
        || configuration.AllowedUserIds.Any(value => Guid.TryParse(value, out var allowed) && allowed == userId);
}
