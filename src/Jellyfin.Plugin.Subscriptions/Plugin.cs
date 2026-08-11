using System.Globalization;
using Jellyfin.Plugin.Subscriptions.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.Subscriptions;

/// <summary>The Jellyfin SubNotify plugin entry point.</summary>
public sealed class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    internal const string DisplayName = "Jellyfin SubNotify";
    internal event Action? WebEnhancerRestoreRequested;

    /// <summary>Initializes a new plugin instance.</summary>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    /// <inheritdoc />
    public override string Name => DisplayName;

    /// <inheritdoc />
    public override string Description => "订阅通知增强：用户级演员、媒体库和标签订阅。";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("f171de1e-4bc4-4e12-9f95-4579284c5095");

    /// <summary>Gets the current plugin instance.</summary>
    public static Plugin? Instance { get; private set; }

    /// <inheritdoc />
    public override void OnUninstalling()
    {
        WebEnhancerRestoreRequested?.Invoke();
        base.OnUninstalling();
    }

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        return
        [
            new PluginPageInfo
            {
                Name = Name,
                EmbeddedResourcePath = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}.Configuration.configPage.html",
                    GetType().Namespace)
            }
        ];
    }
}
