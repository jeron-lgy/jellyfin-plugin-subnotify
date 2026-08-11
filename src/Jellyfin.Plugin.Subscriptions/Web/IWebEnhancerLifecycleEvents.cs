using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Subscriptions.Web;

/// <summary>Decouples Web file reconciliation from Jellyfin plugin lifecycle types.</summary>
public interface IWebEnhancerLifecycleEvents
{
    /// <summary>Occurs after the administrator saves plugin configuration.</summary>
    event Action? ConfigurationChanged;

    /// <summary>Occurs immediately before Jellyfin uninstalls the plugin.</summary>
    event Action? RestoreRequested;
}

/// <summary>Adapts Jellyfin plugin callbacks into host-independent enhancer events.</summary>
public sealed class PluginWebEnhancerLifecycleEvents : IWebEnhancerLifecycleEvents
{
    /// <summary>Initializes and attaches the lifecycle adapter.</summary>
    public PluginWebEnhancerLifecycleEvents()
    {
        if (Plugin.Instance is { } plugin)
        {
            plugin.ConfigurationChanged += OnPluginConfigurationChanged;
            plugin.WebEnhancerRestoreRequested += OnRestoreRequested;
        }
    }

    /// <inheritdoc />
    public event Action? ConfigurationChanged;

    /// <inheritdoc />
    public event Action? RestoreRequested;

    private void OnPluginConfigurationChanged(object? sender, BasePluginConfiguration configuration) =>
        ConfigurationChanged?.Invoke();

    private void OnRestoreRequested() => RestoreRequested?.Invoke();
}
