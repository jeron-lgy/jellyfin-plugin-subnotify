using System.ComponentModel.DataAnnotations;
using Jellyfin.Plugin.Subscriptions.Configuration;
using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Providers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Subscriptions.Api;

/// <summary>Authenticated current-user ntfy topic provisioning.</summary>
[ApiController]
[Authorize]
[Route("Subscriptions/Providers/Ntfy/Channels")]
[Produces("application/json")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class NtfyChannelProvisioningController : ControllerBase
{
    private readonly INtfyChannelProvisioningService _provisioningService;
    private readonly ISubscriptionConfigurationProvider _configurationProvider;

    /// <summary>Initializes the controller.</summary>
    public NtfyChannelProvisioningController(
        INtfyChannelProvisioningService provisioningService,
        ISubscriptionConfigurationProvider configurationProvider)
    {
        _provisioningService = provisioningService;
        _configurationProvider = configurationProvider;
    }

    /// <summary>Creates a random user-owned capability topic and encrypted channel.</summary>
    [HttpPost]
    [ProducesResponseType<NtfyChannelProvisioningResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<NtfyChannelProvisioningResponse>> Provision(
        [FromBody] ProvisionNtfyChannelRequest request,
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
            || !configuration.AllowedProviders.Contains(NtfyIntegrationService.ProviderKey, StringComparer.OrdinalIgnoreCase))
        {
            return Problem(statusCode: StatusCodes.Status403Forbidden, title: "ntfy provisioning is not available");
        }

        if (string.IsNullOrWhiteSpace(request.Name)
            || !NotificationSource.TryNormalize(request.NotificationSourceName, out var notificationSourceName)
            || !Enum.IsDefined(request.PrivacyLevel))
        {
            return ValidationProblem("Invalid ntfy channel options.");
        }

        try
        {
            var result = await _provisioningService.ProvisionAsync(
                currentUserId,
                new NotificationChannelSetupOptions(
                    request.Name.Trim(),
                    notificationSourceName,
                    request.PrivacyLevel,
                    request.IsDefault),
                cancellationToken).ConfigureAwait(false);
            return Created(
                $"Subscriptions/Providers/Ntfy/Channels/{result.ChannelId:D}/Provisioning",
                ToResponse(result));
        }
        catch (NotificationProviderException exception)
        {
            return Problem(
                statusCode: exception.Retryable
                    ? StatusCodes.Status503ServiceUnavailable
                    : StatusCodes.Status409Conflict,
                title: "ntfy channel could not be provisioned",
                detail: exception.Code);
        }
    }

    /// <summary>Reveals subscription details only for a current-user-owned ntfy channel.</summary>
    [HttpGet("{channelId:guid}/Provisioning")]
    [ProducesResponseType<NtfyChannelProvisioningResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<NtfyChannelProvisioningResponse>> Get(
        Guid channelId,
        CancellationToken cancellationToken)
    {
        if (!JellyfinPrincipal.TryGetUserId(User, out var currentUserId))
        {
            return Unauthorized();
        }

        try
        {
            var result = await _provisioningService.GetAsync(
                currentUserId,
                channelId,
                cancellationToken).ConfigureAwait(false);
            return result is null ? NotFound() : Ok(ToResponse(result));
        }
        catch (NotificationProviderException exception)
        {
            return Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "ntfy provisioning details are unavailable",
                detail: exception.Code);
        }
    }

    private static NtfyChannelProvisioningResponse ToResponse(NtfyChannelProvisioning value) => new(
        value.ChannelId,
        value.ServerUrl,
        value.Topic,
        value.AndroidDeepLink,
        value.WebTopicUrl,
        value.AndroidDownloadUrl,
        value.IosDownloadUrl,
        value.RequiresReprovisioning);

    private static bool IsUserAllowed(Guid userId, SubscriptionRuntimeOptions configuration) =>
        configuration.AllowAllAuthorizedUsers
        || configuration.AllowedUserIds.Any(value => Guid.TryParse(value, out var allowed) && allowed == userId);
}

/// <summary>Creates a current-user ntfy channel without accepting a topic or user ID.</summary>
public sealed record ProvisionNtfyChannelRequest
{
    /// <summary>Gets the display name.</summary>
    [Required]
    [StringLength(128, MinimumLength = 1)]
    public required string Name { get; init; }

    /// <summary>Gets the source name displayed at the start of notification titles.</summary>
    [StringLength(NotificationSource.MaximumLength, MinimumLength = 1)]
    public string NotificationSourceName { get; init; } = NotificationSource.DefaultName;

    /// <summary>Gets the privacy policy applied before ntfy receives a message.</summary>
    public required PrivacyLevel PrivacyLevel { get; init; }

    /// <summary>Gets whether the channel participates in default routing.</summary>
    public bool IsDefault { get; init; }
}

/// <summary>Explicit provisioning data shown only to the authenticated channel owner.</summary>
public sealed record NtfyChannelProvisioningResponse(
    Guid ChannelId,
    string ServerUrl,
    string Topic,
    string AndroidDeepLink,
    string WebTopicUrl,
    string AndroidDownloadUrl,
    string IosDownloadUrl,
    bool RequiresReprovisioning);
