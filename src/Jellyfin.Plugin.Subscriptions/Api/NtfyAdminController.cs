using System.ComponentModel.DataAnnotations;
using Jellyfin.Plugin.Subscriptions.Providers;
using MediaBrowser.Common.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Subscriptions.Api;

/// <summary>Administrator-only self-hosted ntfy publisher configuration.</summary>
[ApiController]
[Authorize(Policy = Policies.RequiresElevation)]
[Route("Subscriptions/Admin/Providers/Ntfy")]
[Produces("application/json")]
public sealed class NtfyAdminController : ControllerBase
{
    private readonly INtfyIntegrationService _integrationService;

    /// <summary>Initializes the controller.</summary>
    public NtfyAdminController(INtfyIntegrationService integrationService)
    {
        _integrationService = integrationService;
    }

    /// <summary>Gets integration state and the plaintext token for the elevated administrator UI.</summary>
    [HttpGet]
    [ProducesResponseType<NtfyIntegrationResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<NtfyIntegrationResponse>> Get(CancellationToken cancellationToken)
    {
        var status = await _integrationService.GetStatusAsync(cancellationToken).ConfigureAwait(false);
        var configuration = await _integrationService.GetConfigurationAsync(cancellationToken).ConfigureAwait(false);
        return Ok(ToResponse(status, configuration));
    }

    /// <summary>Saves a replacement server URL and publisher token and returns it to the elevated administrator UI.</summary>
    [HttpPut]
    [ProducesResponseType<NtfyIntegrationResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<NtfyIntegrationResponse>> Configure(
        [FromBody] ConfigureNtfyIntegrationRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var status = await _integrationService.ConfigureAsync(
                request.BaseUrl,
                request.AccessToken,
                request.AndroidDownloadUrl,
                request.IosDownloadUrl,
                cancellationToken).ConfigureAwait(false);
            var configuration = await _integrationService.GetConfigurationAsync(cancellationToken).ConfigureAwait(false);
            return Ok(ToResponse(status, configuration));
        }
        catch (ArgumentException)
        {
            return ValidationProblem("Invalid ntfy HTTPS URL or publisher access token.");
        }
    }

    /// <summary>Deletes the server-wide ntfy integration without touching user history.</summary>
    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(CancellationToken cancellationToken)
    {
        await _integrationService.DeleteAsync(cancellationToken).ConfigureAwait(false);
        return NoContent();
    }

    private static NtfyIntegrationResponse ToResponse(
        NtfyIntegrationStatus status,
        NtfyConnectionConfiguration? configuration) => new(
        status.Configured,
        status.Enabled,
        status.BaseUrl,
        configuration?.AccessToken,
        configuration?.AndroidDownloadUrl.AbsoluteUri,
        configuration?.IosDownloadUrl.AbsoluteUri,
        status.ConfigHint,
        status.UpdatedAt);
}

/// <summary>A secret-bearing administrator request.</summary>
public sealed record ConfigureNtfyIntegrationRequest
{
    /// <summary>Gets the public HTTPS origin of the self-hosted ntfy server.</summary>
    [Required]
    [StringLength(2048, MinimumLength = 9)]
    public required string BaseUrl { get; init; }

    /// <summary>Gets a write-only publisher account access token.</summary>
    [Required]
    [StringLength(32, MinimumLength = 32)]
    public required string AccessToken { get; init; }

    /// <summary>Gets the public HTTPS Android APK or installation page address.</summary>
    [StringLength(2048, MinimumLength = 9)]
    public string? AndroidDownloadUrl { get; init; }

    /// <summary>Gets the public HTTPS iPhone App Store or installation page address.</summary>
    [StringLength(2048, MinimumLength = 9)]
    public string? IosDownloadUrl { get; init; }
}

/// <summary>Administrator ntfy integration state. Only elevated administrators can read it.</summary>
public sealed record NtfyIntegrationResponse(
    bool Configured,
    bool Enabled,
    string? BaseUrl,
    string? AccessToken,
    string? AndroidDownloadUrl,
    string? IosDownloadUrl,
    string? ConfigHint,
    DateTimeOffset? UpdatedAt);
