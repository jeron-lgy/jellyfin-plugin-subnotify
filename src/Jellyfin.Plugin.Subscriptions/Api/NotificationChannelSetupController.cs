using System.ComponentModel.DataAnnotations;
using Jellyfin.Plugin.Subscriptions.Configuration;
using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Providers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Subscriptions.Api;

/// <summary>Authenticated provider-owned interactive channel setup sessions.</summary>
[ApiController]
[Authorize]
[Route("Subscriptions/Providers/{providerKey}/SetupSessions")]
[Produces("application/json")]
public sealed class NotificationChannelSetupController : ControllerBase
{
    private readonly IReadOnlyDictionary<string, INotificationChannelSetupHandler> _handlers;
    private readonly ISubscriptionConfigurationProvider _configurationProvider;

    /// <summary>Initializes the controller.</summary>
    public NotificationChannelSetupController(
        IEnumerable<INotificationChannelSetupHandler> handlers,
        ISubscriptionConfigurationProvider configurationProvider)
    {
        _handlers = handlers.ToDictionary(handler => handler.ProviderKey, StringComparer.OrdinalIgnoreCase);
        _configurationProvider = configurationProvider;
    }

    /// <summary>Begins an interactive provider setup session for the current user.</summary>
    [HttpPost]
    [ProducesResponseType<NotificationChannelSetupSessionResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<NotificationChannelSetupSessionResponse>> Begin(
        string providerKey,
        [FromBody] BeginNotificationChannelSetupRequest request,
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

        if (!_handlers.TryGetValue(providerKey, out var handler)
            || !configuration.AllowedProviders.Contains(providerKey, StringComparer.OrdinalIgnoreCase)
            || !IsUserAllowed(currentUserId, configuration))
        {
            return Problem(statusCode: StatusCodes.Status403Forbidden, title: "This provider setup is not available");
        }

        if (string.IsNullOrWhiteSpace(request.Name)
            || !NotificationSource.TryNormalize(request.NotificationSourceName, out var notificationSourceName)
            || !Enum.IsDefined(request.PrivacyLevel))
        {
            return ValidationProblem("Invalid channel setup options.");
        }

        try
        {
            var session = await handler.BeginAsync(
                currentUserId,
                new NotificationChannelSetupOptions(
                    request.Name.Trim(),
                    notificationSourceName,
                    request.PrivacyLevel,
                    request.IsDefault),
                cancellationToken).ConfigureAwait(false);
            var response = ToResponse(session);
            return Created(
                $"Subscriptions/Providers/{Uri.EscapeDataString(providerKey)}/SetupSessions/{session.Id:D}",
                response);
        }
        catch (NotificationProviderException exception)
        {
            return Problem(
                statusCode: exception.Retryable
                    ? StatusCodes.Status503ServiceUnavailable
                    : StatusCodes.Status409Conflict,
                title: "Channel setup could not be started",
                detail: exception.Code);
        }
    }

    /// <summary>Polls one current-user setup session.</summary>
    [HttpGet("{sessionId:guid}")]
    [ProducesResponseType<NotificationChannelSetupPollResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<NotificationChannelSetupPollResponse>> Poll(
        string providerKey,
        Guid sessionId,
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

        if (!_handlers.TryGetValue(providerKey, out var handler))
        {
            return NotFound();
        }

        if (!configuration.AllowedProviders.Contains(providerKey, StringComparer.OrdinalIgnoreCase)
            || !IsUserAllowed(currentUserId, configuration))
        {
            return Problem(statusCode: StatusCodes.Status403Forbidden, title: "This provider setup is no longer available");
        }

        try
        {
            var result = await handler.PollAsync(currentUserId, sessionId, cancellationToken).ConfigureAwait(false);
            return result is null
                ? NotFound()
                : Ok(new NotificationChannelSetupPollResponse(
                    result.Status,
                    result.PollAfterSeconds,
                    result.ChannelId,
                    result.TestErrorCode));
        }
        catch (NotificationProviderException exception)
        {
            return Problem(
                statusCode: StatusCodes.Status502BadGateway,
                title: "Channel setup polling failed",
                detail: exception.Code);
        }
    }

    /// <summary>Cancels one current-user setup session.</summary>
    [HttpDelete("{sessionId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Cancel(
        string providerKey,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        if (!JellyfinPrincipal.TryGetUserId(User, out var currentUserId))
        {
            return Unauthorized();
        }

        return _handlers.TryGetValue(providerKey, out var handler)
            && await handler.CancelAsync(currentUserId, sessionId, cancellationToken).ConfigureAwait(false)
            ? NoContent()
            : NotFound();
    }

    private static NotificationChannelSetupSessionResponse ToResponse(NotificationChannelSetupSession session) => new(
        session.Id,
        session.QrCodeUrl.AbsoluteUri,
        session.ExpiresAt,
        session.PollAfterSeconds);

    private static bool IsUserAllowed(Guid userId, SubscriptionRuntimeOptions configuration) =>
        configuration.AllowAllAuthorizedUsers
        || configuration.AllowedUserIds.Any(value => Guid.TryParse(value, out var allowed) && allowed == userId);
}

/// <summary>Starts a user-owned interactive channel setup.</summary>
public sealed record BeginNotificationChannelSetupRequest
{
    /// <summary>Gets the channel display name.</summary>
    [Required]
    [StringLength(128, MinimumLength = 1)]
    public required string Name { get; init; }

    /// <summary>Gets the source name displayed at the start of notification titles.</summary>
    [StringLength(NotificationSource.MaximumLength, MinimumLength = 1)]
    public string NotificationSourceName { get; init; } = NotificationSource.DefaultName;

    /// <summary>Gets the channel privacy policy.</summary>
    public required PrivacyLevel PrivacyLevel { get; init; }

    /// <summary>Gets whether the channel is part of the default route.</summary>
    public bool IsDefault { get; init; }
}

/// <summary>A nonsecret interactive setup session.</summary>
public sealed record NotificationChannelSetupSessionResponse(
    Guid Id,
    string QrCodeUrl,
    DateTimeOffset ExpiresAt,
    int PollAfterSeconds);

/// <summary>Nonsecret setup progress.</summary>
public sealed record NotificationChannelSetupPollResponse(
    string Status,
    int PollAfterSeconds,
    Guid? ChannelId,
    string? TestErrorCode);
