using System.ComponentModel.DataAnnotations;
using Jellyfin.Plugin.Subscriptions.Providers;
using MediaBrowser.Common.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Subscriptions.Api;

/// <summary>Administrator-only WxPusher standard application configuration.</summary>
[ApiController]
[Authorize(Policy = Policies.RequiresElevation)]
[Route("Subscriptions/Admin/Providers/WxPusher")]
[Produces("application/json")]
public sealed class WxPusherAdminController : ControllerBase
{
    private readonly IWxPusherIntegrationService _integrationService;

    /// <summary>Initializes the controller.</summary>
    public WxPusherAdminController(IWxPusherIntegrationService integrationService)
    {
        _integrationService = integrationService;
    }

    /// <summary>Gets nonsecret integration state.</summary>
    [HttpGet]
    [ProducesResponseType<WxPusherIntegrationResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WxPusherIntegrationResponse>> Get(CancellationToken cancellationToken) =>
        Ok(ToResponse(await _integrationService.GetStatusAsync(cancellationToken).ConfigureAwait(false)));

    /// <summary>Saves a replacement app token without returning it.</summary>
    [HttpPut]
    [ProducesResponseType<WxPusherIntegrationResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WxPusherIntegrationResponse>> Configure(
        [FromBody] ConfigureWxPusherIntegrationRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(ToResponse(await _integrationService.ConfigureAsync(
                request.AppToken,
                cancellationToken).ConfigureAwait(false)));
        }
        catch (ArgumentException)
        {
            return ValidationProblem("Invalid WxPusher appToken.");
        }
    }

    /// <summary>Deletes the server-wide credential without touching user channel history.</summary>
    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(CancellationToken cancellationToken)
    {
        await _integrationService.DeleteAsync(cancellationToken).ConfigureAwait(false);
        return NoContent();
    }

    private static WxPusherIntegrationResponse ToResponse(WxPusherIntegrationStatus status) => new(
        status.Configured,
        status.Enabled,
        status.ConfigHint,
        status.UpdatedAt);
}

/// <summary>A secret-bearing administrator request. The token is never returned.</summary>
public sealed record ConfigureWxPusherIntegrationRequest
{
    /// <summary>Gets the WxPusher standard application token.</summary>
    [Required]
    [StringLength(256, MinimumLength = 11)]
    public required string AppToken { get; init; }
}

/// <summary>Nonsecret administrator WxPusher integration state.</summary>
public sealed record WxPusherIntegrationResponse(
    bool Configured,
    bool Enabled,
    string? ConfigHint,
    DateTimeOffset? UpdatedAt);
