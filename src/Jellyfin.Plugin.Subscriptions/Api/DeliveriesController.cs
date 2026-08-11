using System.Text.Json;
using Jellyfin.Plugin.Subscriptions.Configuration;
using Jellyfin.Plugin.Subscriptions.Data;
using Jellyfin.Plugin.Subscriptions.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Subscriptions.Api;

/// <summary>Authenticated, current-user-only delivery history and retry endpoints.</summary>
[ApiController]
[Authorize]
[Route("Subscriptions/Deliveries")]
[Produces("application/json")]
public sealed class DeliveriesController : ControllerBase
{
    private readonly IDeliveryRepository _repository;
    private readonly ISubscriptionConfigurationProvider _configurationProvider;
    private readonly TimeProvider _timeProvider;

    /// <summary>Initializes the controller.</summary>
    public DeliveriesController(
        IDeliveryRepository repository,
        ISubscriptionConfigurationProvider configurationProvider,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _configurationProvider = configurationProvider;
        _timeProvider = timeProvider;
    }

    /// <summary>Lists recent deliveries without media titles, URLs, payloads or protected configuration.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<DeliveryHistoryResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DeliveryHistoryResponse>>> List(
        [FromQuery] int limit = 50,
        [FromQuery] int offset = 0,
        CancellationToken cancellationToken = default)
    {
        if (!JellyfinPrincipal.TryGetUserId(User, out var currentUserId))
        {
            return Unauthorized();
        }

        var rows = await _repository.ListForUserAsync(
            currentUserId,
            Math.Clamp(limit, 1, 100),
            Math.Max(0, offset),
            cancellationToken).ConfigureAwait(false);
        return Ok(rows.Select(ToResponse).ToArray());
    }

    /// <summary>Retries a terminal current-user delivery after all normal dispatcher checks run again.</summary>
    [HttpPost("{deliveryId:guid}/Retry")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Retry(Guid deliveryId, CancellationToken cancellationToken)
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

        if (!configuration.AllowAllAuthorizedUsers
            && !configuration.AllowedUserIds.Any(value =>
                Guid.TryParse(value, out var allowedUserId) && allowedUserId == currentUserId))
        {
            return Forbid();
        }

        return await _repository.RetryAsync(
            currentUserId,
            deliveryId,
            _timeProvider.GetUtcNow(),
            cancellationToken).ConfigureAwait(false)
            ? NoContent()
            : NotFound();
    }

    private static DeliveryHistoryResponse ToResponse(DeliveryHistoryEntry entry)
    {
        IReadOnlyList<Guid> subscriptionIds;
        try
        {
            subscriptionIds = (JsonSerializer.Deserialize<string[]>(entry.MatchedSubscriptionsJson) ?? [])
                .Select(value => Guid.TryParse(value, out var id) ? id : (Guid?)null)
                .Where(id => id.HasValue)
                .Select(id => id!.Value)
                .ToArray();
        }
        catch (JsonException)
        {
            subscriptionIds = [];
        }

        return new DeliveryHistoryResponse(
            entry.Id,
            entry.ChannelName,
            entry.Provider,
            entry.Status,
            entry.AttemptCount,
            entry.CreatedAt,
            entry.SentAt,
            entry.NextAttemptAt,
            entry.ErrorCode,
            subscriptionIds,
            entry.Status is DeliveryStatus.Failed or DeliveryStatus.Skipped);
    }
}
