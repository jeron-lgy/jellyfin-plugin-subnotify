using Jellyfin.Plugin.Subscriptions.Compatibility;
using Jellyfin.Plugin.Subscriptions.Configuration;
using Jellyfin.Plugin.Subscriptions.Core;
using Jellyfin.Plugin.Subscriptions.Data;
using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Providers;
using Jellyfin.Plugin.Subscriptions.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Subscriptions.Api;

/// <summary>Authenticated, current-user-only subscription endpoints.</summary>
[ApiController]
[Authorize]
[Route("Subscriptions")]
[Produces("application/json")]
public sealed class SubscriptionsController : ControllerBase
{
    private readonly ISubscriptionRepository _repository;
    private readonly IUserMediaAccessPolicy _accessPolicy;
    private readonly INotificationProviderCatalog _providerCatalog;
    private readonly ISubscriptionConfigurationProvider _configurationProvider;
    private readonly IWebEnhancerStatus _webEnhancerStatus;
    private readonly IReadOnlyDictionary<string, IProviderAvailabilityProbe> _availabilityProbes;

    /// <summary>Initializes the controller.</summary>
    public SubscriptionsController(
        ISubscriptionRepository repository,
        IUserMediaAccessPolicy accessPolicy,
        INotificationProviderCatalog providerCatalog,
        ISubscriptionConfigurationProvider configurationProvider,
        IWebEnhancerStatus webEnhancerStatus,
        IEnumerable<IProviderAvailabilityProbe> availabilityProbes)
    {
        _repository = repository;
        _accessPolicy = accessPolicy;
        _providerCatalog = providerCatalog;
        _configurationProvider = configurationProvider;
        _webEnhancerStatus = webEnhancerStatus;
        _availabilityProbes = availabilityProbes.ToDictionary(probe => probe.Key, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Gets nonsecret runtime readiness.</summary>
    [HttpGet("Status")]
    [ProducesResponseType<SubscriptionStatusResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<SubscriptionStatusResponse>> GetStatus(CancellationToken cancellationToken)
    {
        var enhancer = _webEnhancerStatus.Current;
        var configuration = _configurationProvider.Current;
        var administratorAvailability = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var probe in _availabilityProbes.Values)
        {
            administratorAvailability[probe.Key] = await probe.IsAvailableAsync(cancellationToken).ConfigureAwait(false);
        }
        var allowedProviders = new HashSet<string>(
            configuration?.AllowedProviders ?? [],
            StringComparer.OrdinalIgnoreCase);
        var providers = _providerCatalog.GetAll()
            .Select(provider =>
            {
                var allowed = allowedProviders.Contains(provider.Key);
                var adminConfigured = !provider.RequiresAdminConfiguration
                    || (administratorAvailability.TryGetValue(provider.Key, out var availableByAdministrator)
                        && availableByAdministrator);
                var available = provider.Implemented && allowed && adminConfigured;
                var reason = available
                    ? null
                    : !provider.Implemented
                        ? "not_implemented"
                        : !allowed
                            ? "provider_not_allowed"
                            : "admin_setup_required";
                return provider with { Available = available, AvailabilityReason = reason };
            })
            .ToArray();
        return Ok(new SubscriptionStatusResponse(
            configuration?.Enabled ?? false,
            WriteApiReady: _accessPolicy.IsReady,
            DeliveryReady: providers.Any(provider => provider.Available),
            WebEnhancerReady: enhancer.Installed,
            WebEnhancerStatus: enhancer.Code,
            WebIndexHashPrefix: enhancer.IndexHashPrefix,
            CompatibilityTarget: JellyfinCompatibility.DisplayName,
            Providers: providers));
    }

    /// <summary>Lists subscriptions owned by the current Jellyfin user.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<SubscriptionResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<SubscriptionResponse>>> List(CancellationToken cancellationToken)
    {
        if (!JellyfinPrincipal.TryGetUserId(User, out var currentUserId))
        {
            return Unauthorized();
        }

        var subscriptions = await _repository.ListAsync(currentUserId, cancellationToken).ConfigureAwait(false);
        return Ok(subscriptions.Select(ToResponse).ToArray());
    }

    /// <summary>Creates a subscription after the target-version access adapter permits it.</summary>
    [HttpPost]
    [ProducesResponseType<SubscriptionResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SubscriptionResponse>> Create(
        [FromBody] CreateSubscriptionRequest request,
        CancellationToken cancellationToken)
    {
        var configuration = _configurationProvider.Current;
        if (configuration is null || !configuration.Enabled)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Subscriptions are disabled");
        }

        if (request.ScopeType == SubscriptionScopeType.Library && request.ScopeLibraryId is null)
        {
            return ValidationProblem("A library-scoped subscription requires ScopeLibraryId.");
        }

        if (request.ScopeType == SubscriptionScopeType.AllAuthorizedLibraries && request.ScopeLibraryId is not null)
        {
            return ValidationProblem("AllAuthorizedLibraries cannot include ScopeLibraryId.");
        }

        if (!JellyfinPrincipal.TryGetUserId(User, out var currentUserId))
        {
            return Unauthorized();
        }

        if (!IsUserAllowed(currentUserId, configuration)
            || !configuration.AllowedTargetTypes.Contains(request.TargetType))
        {
            return Problem(statusCode: StatusCodes.Status403Forbidden, title: "Subscriptions are not allowed for this user or target type");
        }

        if (string.IsNullOrWhiteSpace(request.TargetId) || string.IsNullOrWhiteSpace(request.TargetName))
        {
            return ValidationProblem("TargetId and TargetName cannot be blank.");
        }

        var decision = await _accessPolicy.CanCreateSubscriptionAsync(
            currentUserId,
            request.TargetType,
            request.TargetId,
            request.ScopeType,
            request.ScopeLibraryId,
            cancellationToken).ConfigureAwait(false);
        if (!decision.Allowed)
        {
            return Problem(statusCode: StatusCodes.Status403Forbidden, title: "Media access could not be verified", detail: decision.Code);
        }

        if (await _repository.CountAsync(currentUserId, cancellationToken).ConfigureAwait(false)
            >= Math.Clamp(configuration.MaxSubscriptionsPerUser, 1, 10_000))
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "Subscription limit reached");
        }

        var normalizedTargetId = NormalizeTargetId(request.TargetType, request.TargetId);
        var now = DateTimeOffset.UtcNow;
        var subscription = new Subscription
        {
            Id = Guid.NewGuid(),
            UserId = currentUserId,
            TargetType = request.TargetType,
            TargetId = normalizedTargetId,
            TargetName = request.TargetName.Trim(),
            NormalizedName = request.TargetName.Trim().ToUpperInvariant(),
            ScopeType = request.ScopeType,
            ScopeLibraryId = request.ScopeLibraryId,
            Enabled = true,
            CreatedAt = now,
            UpdatedAt = now
        };

        await _repository.CreateAsync(subscription, cancellationToken).ConfigureAwait(false);
        return Created($"Subscriptions/{subscription.Id:D}", ToResponse(subscription));
    }

    /// <summary>Updates scope, routing and enabled state for a current-user subscription.</summary>
    [HttpPut("{subscriptionId:guid}")]
    [ProducesResponseType<SubscriptionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SubscriptionResponse>> Update(
        Guid subscriptionId,
        [FromBody] UpdateSubscriptionRequest request,
        CancellationToken cancellationToken)
    {
        var configuration = _configurationProvider.Current;
        if (configuration is null || !configuration.Enabled)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Subscriptions are disabled");
        }

        if (!TryValidateScope(request.ScopeType, request.ScopeLibraryId, out var scopeError))
        {
            return ValidationProblem(scopeError);
        }

        if (request.ChannelIds is { Count: > 20 })
        {
            return ValidationProblem("A subscription cannot route to more than 20 channels.");
        }

        if (!JellyfinPrincipal.TryGetUserId(User, out var currentUserId))
        {
            return Unauthorized();
        }

        var existing = await _repository.GetAsync(currentUserId, subscriptionId, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return NotFound();
        }

        if (!IsUserAllowed(currentUserId, configuration)
            || !configuration.AllowedTargetTypes.Contains(existing.TargetType))
        {
            return Problem(statusCode: StatusCodes.Status403Forbidden, title: "Subscriptions are not allowed for this user or target type");
        }

        var decision = await _accessPolicy.CanCreateSubscriptionAsync(
            currentUserId,
            existing.TargetType,
            existing.TargetId,
            request.ScopeType,
            request.ScopeLibraryId,
            cancellationToken).ConfigureAwait(false);
        if (!decision.Allowed)
        {
            return Problem(statusCode: StatusCodes.Status403Forbidden, title: "Media access could not be verified", detail: decision.Code);
        }

        var updated = existing with
        {
            ScopeType = request.ScopeType,
            ScopeLibraryId = request.ScopeLibraryId,
            Enabled = request.Enabled,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        if (!await _repository.UpdateAsync(currentUserId, updated, cancellationToken).ConfigureAwait(false))
        {
            return NotFound();
        }

        if (request.ChannelIds is not null
            && !await _repository.SetChannelOverridesAsync(
                currentUserId,
                subscriptionId,
                request.ChannelIds,
                cancellationToken).ConfigureAwait(false))
        {
            await _repository.UpdateAsync(currentUserId, existing, cancellationToken).ConfigureAwait(false);
            return ValidationProblem("Every selected channel must belong to the current user.");
        }

        return Ok(ToResponse(updated));
    }

    /// <summary>Deletes only a subscription owned by the current user.</summary>
    [HttpDelete("{subscriptionId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid subscriptionId, CancellationToken cancellationToken)
    {
        if (!JellyfinPrincipal.TryGetUserId(User, out var currentUserId))
        {
            return Unauthorized();
        }

        var deleted = await _repository.DeleteAsync(currentUserId, subscriptionId, cancellationToken).ConfigureAwait(false);
        return deleted ? NoContent() : NotFound();
    }

    /// <summary>Gets explicit channel overrides for a current-user subscription.</summary>
    [HttpGet("{subscriptionId:guid}/Channels")]
    [ProducesResponseType<IReadOnlyList<Guid>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<Guid>>> GetChannels(
        Guid subscriptionId,
        CancellationToken cancellationToken)
    {
        if (!JellyfinPrincipal.TryGetUserId(User, out var currentUserId))
        {
            return Unauthorized();
        }

        if (await _repository.GetAsync(currentUserId, subscriptionId, cancellationToken).ConfigureAwait(false) is null)
        {
            return NotFound();
        }

        return Ok(await _repository.GetChannelOverridesAsync(
            currentUserId,
            subscriptionId,
            cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Replaces explicit channel overrides using only current-user-owned records.</summary>
    [HttpPut("{subscriptionId:guid}/Channels")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SetChannels(
        Guid subscriptionId,
        [FromBody] SetSubscriptionChannelsRequest request,
        CancellationToken cancellationToken)
    {
        if (!JellyfinPrincipal.TryGetUserId(User, out var currentUserId))
        {
            return Unauthorized();
        }

        if (request.ChannelIds.Count > 20)
        {
            return ValidationProblem("A subscription cannot route to more than 20 channels.");
        }

        var updated = await _repository.SetChannelOverridesAsync(
            currentUserId,
            subscriptionId,
            request.ChannelIds,
            cancellationToken).ConfigureAwait(false);
        return updated ? NoContent() : BadRequest();
    }

    private static string NormalizeTargetId(SubscriptionTargetType targetType, string targetId)
    {
        var trimmed = targetId.Trim();
        return targetType is SubscriptionTargetType.Actor or SubscriptionTargetType.Library
            && Guid.TryParse(trimmed, out var id)
                ? id.ToString("D")
                : trimmed;
    }

    private static bool TryValidateScope(
        SubscriptionScopeType scopeType,
        Guid? scopeLibraryId,
        out string error)
    {
        if (scopeType == SubscriptionScopeType.Library && scopeLibraryId is null)
        {
            error = "A library-scoped subscription requires ScopeLibraryId.";
            return false;
        }

        if (scopeType == SubscriptionScopeType.AllAuthorizedLibraries && scopeLibraryId is not null)
        {
            error = "AllAuthorizedLibraries cannot include ScopeLibraryId.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static SubscriptionResponse ToResponse(Subscription subscription) => new(
        subscription.Id,
        subscription.TargetType,
        subscription.TargetId,
        subscription.TargetName,
        subscription.ScopeType,
        subscription.ScopeLibraryId,
        subscription.Enabled,
        subscription.CreatedAt,
        subscription.UpdatedAt);

    private static bool IsUserAllowed(Guid userId, SubscriptionRuntimeOptions configuration) =>
        configuration.AllowAllAuthorizedUsers
        || configuration.AllowedUserIds.Any(value => Guid.TryParse(value, out var allowed) && allowed == userId);
}
