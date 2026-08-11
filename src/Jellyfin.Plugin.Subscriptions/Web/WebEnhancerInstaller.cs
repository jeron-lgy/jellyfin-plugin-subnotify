using System.Security.Cryptography;
using System.Text;
using Jellyfin.Plugin.Subscriptions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Subscriptions.Web;

/// <summary>Installs the same-origin enhancer loader only into exact, allowlisted Jellyfin Web builds.</summary>
public sealed class WebEnhancerInstaller : IHostedService, IWebEnhancerManager
{
    internal const string SupportedIndexSha256 = "d06008c68ab653f91bdefc6aac3a4e654916b97618750403922762b235468f99";
    internal const string SupportedPatchedIndexSha256 = "273f443d2a34e46498486d5efd33467e848f077ca3b053a37c5e42978b9d62a5";
    // The loader marker remains at the first compatible loader revision so the exact patched
    // Jellyfin index hash does not change when only the same-origin embedded script is upgraded.
    internal const string MarkerAttribute = "data-jellyfin-subscriptions-enhancer=\"0.1.0.0\"";
    private const string ScriptTag = "<script defer=\"defer\" src=\"../Subscriptions/Enhancer.js?v=0.1.0.0\" "
        + MarkerAttribute + "></script>";
    private readonly ISubscriptionConfigurationProvider _configurationProvider;
    private readonly ILogger<WebEnhancerInstaller> _logger;
    private readonly IWebEnhancerLifecycleEvents _lifecycleEvents;
    private readonly string _supportedIndexSha256;
    private readonly string _supportedPatchedIndexSha256;
    private readonly SemaphoreSlim _reconcileGate = new(1, 1);
    private WebEnhancerState _current = new(false, "not_started", null);
    private bool _subscribedToPluginEvents;

    /// <summary>Initializes the installer.</summary>
    public WebEnhancerInstaller(
        ISubscriptionConfigurationProvider configurationProvider,
        ILogger<WebEnhancerInstaller> logger,
        IWebEnhancerLifecycleEvents lifecycleEvents)
        : this(
            configurationProvider,
            logger,
            lifecycleEvents,
            SupportedIndexSha256,
            SupportedPatchedIndexSha256)
    {
    }

    internal WebEnhancerInstaller(
        ISubscriptionConfigurationProvider configurationProvider,
        ILogger<WebEnhancerInstaller> logger)
        : this(
            configurationProvider,
            logger,
            new NullWebEnhancerLifecycleEvents(),
            SupportedIndexSha256,
            SupportedPatchedIndexSha256)
    {
    }

    internal WebEnhancerInstaller(
        ISubscriptionConfigurationProvider configurationProvider,
        ILogger<WebEnhancerInstaller> logger,
        string supportedIndexSha256,
        string supportedPatchedIndexSha256)
        : this(
            configurationProvider,
            logger,
            new NullWebEnhancerLifecycleEvents(),
            supportedIndexSha256,
            supportedPatchedIndexSha256)
    {
    }

    internal WebEnhancerInstaller(
        ISubscriptionConfigurationProvider configurationProvider,
        ILogger<WebEnhancerInstaller> logger,
        IWebEnhancerLifecycleEvents lifecycleEvents,
        string supportedIndexSha256,
        string supportedPatchedIndexSha256)
    {
        _configurationProvider = configurationProvider;
        _logger = logger;
        _lifecycleEvents = lifecycleEvents;
        _supportedIndexSha256 = supportedIndexSha256;
        _supportedPatchedIndexSha256 = supportedPatchedIndexSha256;
    }

    /// <inheritdoc />
    public WebEnhancerState Current => Volatile.Read(ref _current);

    /// <inheritdoc />
    public async Task<WebEnhancerState> PrepareUninstallAsync(CancellationToken cancellationToken)
    {
        var configuration = _configurationProvider.Current;
        if (configuration is null)
        {
            SetState(false, "prepare_uninstall_configuration_unavailable", null);
            return Current;
        }

        await ReconcileAsync(configuration, forceRestore: true, cancellationToken).ConfigureAwait(false);
        return Current;
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        SubscribeToPluginEvents();
        var configuration = _configurationProvider.Current;
        if (configuration is null)
        {
            SetState(false, "disabled", null);
            return;
        }

        await ReconcileAsync(configuration, forceRestore: false, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        UnsubscribeFromPluginEvents();
        var configuration = _configurationProvider.Current;
        if (configuration is not null && !configuration.EnableWebEnhancer)
        {
            await ReconcileAsync(configuration, forceRestore: false, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ReconcileAsync(
        SubscriptionRuntimeOptions configuration,
        bool forceRestore,
        CancellationToken cancellationToken)
    {
        await _reconcileGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (forceRestore || !configuration.EnableWebEnhancer)
            {
                await RestoreIfSafeAsync(configuration, cancellationToken).ConfigureAwait(false);
                return;
            }

            await InstallIfSafeAsync(configuration, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _reconcileGate.Release();
        }
    }

    private async Task InstallIfSafeAsync(
        SubscriptionRuntimeOptions configuration,
        CancellationToken cancellationToken)
    {

        var webRoot = string.IsNullOrWhiteSpace(configuration.WebRootPath)
            ? Environment.GetEnvironmentVariable("JELLYFIN_WEB_DIR")
            : configuration.WebRootPath;
        if (string.IsNullOrWhiteSpace(webRoot))
        {
            SetState(false, "web_root_not_configured", null);
            return;
        }

        var indexPath = Path.Combine(Path.GetFullPath(webRoot), "index.html");
        if (!File.Exists(indexPath))
        {
            SetState(false, "index_not_found", null);
            return;
        }

        try
        {
            var index = await File.ReadAllTextAsync(indexPath, cancellationToken).ConfigureAwait(false);
            var indexHash = ComputeSha256(index);
            if (index.Contains(MarkerAttribute, StringComparison.Ordinal))
            {
                if (indexHash.Equals(_supportedPatchedIndexSha256, StringComparison.OrdinalIgnoreCase))
                {
                    SetState(true, "installed", Prefix(indexHash));
                    return;
                }

                SetState(false, "unsupported_index", Prefix(indexHash));
                _logger.LogWarning(
                    "Jellyfin SubNotify Web enhancer rejected an unrecognized patched index hash prefix {IndexHashPrefix}",
                    Prefix(indexHash));
                return;
            }

            if (!indexHash.Equals(_supportedIndexSha256, StringComparison.OrdinalIgnoreCase))
            {
                SetState(false, "unsupported_index", Prefix(indexHash));
                _logger.LogWarning(
                    "Jellyfin SubNotify Web enhancer skipped unsupported index hash prefix {IndexHashPrefix}",
                    Prefix(indexHash));
                return;
            }

            const string closingBody = "</body>";
            var insertionPoint = index.LastIndexOf(closingBody, StringComparison.OrdinalIgnoreCase);
            if (insertionPoint < 0)
            {
                SetState(false, "invalid_index", Prefix(indexHash));
                return;
            }

            var backupPath = indexPath + ".jellyfin-subscriptions.original";
            if (File.Exists(backupPath))
            {
                var backupHash = await ComputeFileSha256Async(backupPath, cancellationToken).ConfigureAwait(false);
                if (!backupHash.Equals(_supportedIndexSha256, StringComparison.OrdinalIgnoreCase))
                {
                    SetState(false, "invalid_backup", Prefix(indexHash));
                    _logger.LogWarning("Jellyfin SubNotify Web enhancer refused to use an invalid original index backup");
                    return;
                }
            }
            else
            {
                File.Copy(indexPath, backupPath, overwrite: false);
            }

            var updated = index.Insert(insertionPoint, ScriptTag);
            var temporaryPath = indexPath + ".jellyfin-subscriptions.tmp";
            await File.WriteAllTextAsync(
                temporaryPath,
                updated,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                cancellationToken).ConfigureAwait(false);
            File.Move(temporaryPath, indexPath, overwrite: true);
            SetState(true, "installed", Prefix(ComputeSha256(updated)));
            _logger.LogInformation("Installed Jellyfin SubNotify Web enhancer for the exact supported Web build");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            SetState(false, "write_failed", null);
            _logger.LogWarning(
                "Jellyfin SubNotify Web enhancer installation failed with exception type {ExceptionType}",
                exception.GetType().Name);
        }
    }

    private async Task RestoreIfSafeAsync(
        SubscriptionRuntimeOptions configuration,
        CancellationToken cancellationToken)
    {
        var webRoot = string.IsNullOrWhiteSpace(configuration.WebRootPath)
            ? Environment.GetEnvironmentVariable("JELLYFIN_WEB_DIR")
            : configuration.WebRootPath;
        if (string.IsNullOrWhiteSpace(webRoot))
        {
            SetState(false, "restore_web_root_not_configured", null);
            return;
        }

        var indexPath = Path.Combine(Path.GetFullPath(webRoot), "index.html");
        if (!File.Exists(indexPath))
        {
            SetState(false, "restore_index_not_found", null);
            return;
        }

        var temporaryPath = indexPath + ".jellyfin-subscriptions.restore.tmp";
        try
        {
            var indexHash = await ComputeFileSha256Async(indexPath, cancellationToken).ConfigureAwait(false);
            if (indexHash.Equals(_supportedIndexSha256, StringComparison.OrdinalIgnoreCase))
            {
                SetState(false, "already_restored", Prefix(indexHash));
                return;
            }

            if (!indexHash.Equals(_supportedPatchedIndexSha256, StringComparison.OrdinalIgnoreCase))
            {
                SetState(false, "restore_blocked_modified_index", Prefix(indexHash));
                _logger.LogWarning(
                    "Jellyfin SubNotify Web enhancer refused to overwrite a modified index hash prefix {IndexHashPrefix}",
                    Prefix(indexHash));
                return;
            }

            var backupPath = indexPath + ".jellyfin-subscriptions.original";
            if (!File.Exists(backupPath))
            {
                SetState(false, "restore_backup_not_found", Prefix(indexHash));
                _logger.LogWarning("Jellyfin SubNotify Web enhancer could not restore because its original backup is missing");
                return;
            }

            var backupHash = await ComputeFileSha256Async(backupPath, cancellationToken).ConfigureAwait(false);
            if (!backupHash.Equals(_supportedIndexSha256, StringComparison.OrdinalIgnoreCase))
            {
                SetState(false, "restore_blocked_invalid_backup", Prefix(indexHash));
                _logger.LogWarning("Jellyfin SubNotify Web enhancer refused to restore an invalid original index backup");
                return;
            }

            File.Copy(backupPath, temporaryPath, overwrite: true);
            var temporaryHash = await ComputeFileSha256Async(temporaryPath, cancellationToken).ConfigureAwait(false);
            if (!temporaryHash.Equals(_supportedIndexSha256, StringComparison.OrdinalIgnoreCase))
            {
                SetState(false, "restore_verification_failed", Prefix(indexHash));
                return;
            }

            File.Move(temporaryPath, indexPath, overwrite: true);
            SetState(false, "restored", Prefix(temporaryHash));
            _logger.LogInformation("Restored the exact original Jellyfin Web index from the subscription enhancer backup");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            SetState(false, "restore_failed", null);
            _logger.LogWarning(
                "Jellyfin SubNotify Web enhancer restoration failed with exception type {ExceptionType}",
                exception.GetType().Name);
        }
        finally
        {
            try
            {
                File.Delete(temporaryPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(
                    "Jellyfin SubNotify Web enhancer could not remove its restore temp file; exception type {ExceptionType}",
                    exception.GetType().Name);
            }
        }
    }

    private void SubscribeToPluginEvents()
    {
        if (_subscribedToPluginEvents)
        {
            return;
        }

        _lifecycleEvents.ConfigurationChanged += OnConfigurationChanged;
        _lifecycleEvents.RestoreRequested += OnWebEnhancerRestoreRequested;
        _subscribedToPluginEvents = true;
    }

    private void UnsubscribeFromPluginEvents()
    {
        if (!_subscribedToPluginEvents)
        {
            return;
        }

        _lifecycleEvents.ConfigurationChanged -= OnConfigurationChanged;
        _lifecycleEvents.RestoreRequested -= OnWebEnhancerRestoreRequested;
        _subscribedToPluginEvents = false;
    }

    private void OnConfigurationChanged() => _ = ReconcileAfterConfigurationChangeAsync();

    private async Task ReconcileAfterConfigurationChangeAsync()
    {
        try
        {
            await Task.Yield();
            if (_configurationProvider.Current is { } configuration)
            {
                await ReconcileAsync(configuration, forceRestore: false, CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception exception)
        {
            _logger.LogError(
                "Jellyfin SubNotify Web enhancer configuration reconciliation failed with exception type {ExceptionType}",
                exception.GetType().Name);
        }
    }

    private void OnWebEnhancerRestoreRequested()
    {
        try
        {
            if (_configurationProvider.Current is { } configuration)
            {
                ReconcileAsync(configuration, forceRestore: true, CancellationToken.None).GetAwaiter().GetResult();
            }
        }
        catch (Exception exception)
        {
            _logger.LogError(
                "Jellyfin SubNotify Web enhancer uninstall restoration failed with exception type {ExceptionType}",
                exception.GetType().Name);
        }
    }

    private static string ComputeSha256(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static async Task<string> ComputeFileSha256Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            useAsync: true);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
    }

    private static string Prefix(string hash) => hash[..12];

    private void SetState(bool installed, string code, string? hashPrefix) =>
        Volatile.Write(ref _current, new WebEnhancerState(installed, code, hashPrefix));

    private sealed class NullWebEnhancerLifecycleEvents : IWebEnhancerLifecycleEvents
    {
        public event Action? ConfigurationChanged
        {
            add { }
            remove { }
        }

        public event Action? RestoreRequested
        {
            add { }
            remove { }
        }
    }
}
