using Jellyfin.Plugin.Subscriptions.Compatibility;
using Jellyfin.Plugin.Subscriptions.Configuration;
using Jellyfin.Plugin.Subscriptions.Data;
using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Events;
using Jellyfin.Plugin.Subscriptions.Providers;
using Jellyfin.Plugin.Subscriptions.Web;
using MediaBrowser.Common.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Subscriptions.Api;

/// <summary>Administrator-only, nonsecret plugin diagnostics.</summary>
[ApiController]
[Authorize(Policy = Policies.RequiresElevation)]
[Route("Subscriptions/Admin")]
[Produces("application/json")]
public sealed class SubscriptionAdminController : ControllerBase
{
    private readonly ISubscriptionDiagnosticsRepository _diagnosticsRepository;
    private readonly ISubscriptionConfigurationProvider _configurationProvider;
    private readonly INotificationProviderCatalog _providerCatalog;
    private readonly IWebEnhancerManager _webEnhancerManager;

    /// <summary>Initializes the controller.</summary>
    public SubscriptionAdminController(
        ISubscriptionDiagnosticsRepository diagnosticsRepository,
        ISubscriptionConfigurationProvider configurationProvider,
        INotificationProviderCatalog providerCatalog,
        IWebEnhancerManager webEnhancerManager)
    {
        _diagnosticsRepository = diagnosticsRepository;
        _configurationProvider = configurationProvider;
        _providerCatalog = providerCatalog;
        _webEnhancerManager = webEnhancerManager;
    }

    /// <summary>Gets nonsecret runtime readiness and aggregate queue counters.</summary>
    [HttpGet("Diagnostics")]
    [ProducesResponseType<SubscriptionAdminDiagnosticsResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<SubscriptionAdminDiagnosticsResponse>> GetDiagnostics(
        CancellationToken cancellationToken)
    {
        var configuration = _configurationProvider.Current;
        var enhancer = _webEnhancerManager.Current;
        var database = await _diagnosticsRepository.GetAsync(cancellationToken).ConfigureAwait(false);
        return Ok(new SubscriptionAdminDiagnosticsResponse(
            Enabled: configuration?.Enabled ?? false,
            WebEnhancerEnabled: configuration?.EnableWebEnhancer ?? false,
            WebEnhancerInstalled: enhancer.Installed,
            WebEnhancerStatus: enhancer.Code,
            WebIndexHashPrefix: enhancer.IndexHashPrefix,
            CompatibilityTarget: JellyfinCompatibility.DisplayName,
            ImplementedProviders: _providerCatalog.GetAll().Where(provider => provider.Implemented).Select(provider => provider.Key).ToArray(),
            SubscriptionCount: database.SubscriptionCount,
            EnabledSubscriptionCount: database.EnabledSubscriptionCount,
            ChannelCount: database.ChannelCount,
            EnabledChannelCount: database.EnabledChannelCount,
            DeliveryCount: database.DeliveryCount,
            DeliveriesByStatus: database.DeliveriesByStatus,
            DueDeliveryCount: database.DueDeliveryCount,
            EventCount: database.EventCount,
            EventsByStatus: database.EventsByStatus,
            DueEventCount: database.DueEventCount,
            RecentEvents: database.RecentEvents));
    }

    /// <summary>Restores the original Jellyfin Web file when every exact-hash safety check passes.</summary>
    [HttpPost("WebEnhancer/PrepareUninstall")]
    [ProducesResponseType<PrepareUninstallResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PrepareUninstallResponse>> PrepareUninstall(
        CancellationToken cancellationToken)
    {
        var state = await _webEnhancerManager.PrepareUninstallAsync(cancellationToken).ConfigureAwait(false);
        var safeToUninstall = state.Code is "restored" or "already_restored";
        return Ok(new PrepareUninstallResponse(
            SafeToUninstall: safeToUninstall,
            Status: state.Code,
            IndexHashPrefix: state.IndexHashPrefix));
    }
}

/// <summary>Nonsecret result of the administrator's prepare-uninstall request.</summary>
public sealed record PrepareUninstallResponse(
    bool SafeToUninstall,
    string Status,
    string? IndexHashPrefix);

/// <summary>Nonsecret administrator diagnostic data.</summary>
public sealed record SubscriptionAdminDiagnosticsResponse(
    bool Enabled,
    bool WebEnhancerEnabled,
    bool WebEnhancerInstalled,
    string WebEnhancerStatus,
    string? WebIndexHashPrefix,
    string CompatibilityTarget,
    IReadOnlyList<string> ImplementedProviders,
    int SubscriptionCount,
    int EnabledSubscriptionCount,
    int ChannelCount,
    int EnabledChannelCount,
    int DeliveryCount,
    IReadOnlyDictionary<DeliveryStatus, int> DeliveriesByStatus,
    int DueDeliveryCount,
    int EventCount,
    IReadOnlyDictionary<MediaEventStatus, int> EventsByStatus,
    int DueEventCount,
    IReadOnlyList<MediaEventDiagnosticEntry> RecentEvents);
