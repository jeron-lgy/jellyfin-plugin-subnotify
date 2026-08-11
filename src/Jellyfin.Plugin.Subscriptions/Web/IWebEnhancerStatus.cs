namespace Jellyfin.Plugin.Subscriptions.Web;

/// <summary>Exposes nonsecret Jellyfin Web enhancer installation state.</summary>
public interface IWebEnhancerStatus
{
    /// <summary>Gets the latest installation state.</summary>
    WebEnhancerState Current { get; }
}

/// <summary>Performs explicit administrator-requested Web enhancer lifecycle operations.</summary>
public interface IWebEnhancerManager : IWebEnhancerStatus
{
    /// <summary>Restores the original Jellyfin Web index only when every safety check succeeds.</summary>
    Task<WebEnhancerState> PrepareUninstallAsync(CancellationToken cancellationToken);
}

/// <summary>A nonsecret enhancer installation snapshot.</summary>
public sealed record WebEnhancerState(bool Installed, string Code, string? IndexHashPrefix);
