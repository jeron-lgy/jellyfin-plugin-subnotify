using System.Security.Cryptography;
using System.Text;
using Jellyfin.Plugin.Subscriptions.Configuration;
using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Web;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class WebEnhancerInstallerTests : IDisposable
{
    private readonly string _temporaryDirectory = Directory.CreateTempSubdirectory("jfs-web-enhancer-tests-").FullName;

    [Fact]
    public async Task StartAsync_RejectsUnknownIndexWithoutWritingFiles()
    {
        const string original = "<html><body>unsupported</body></html>";
        var indexPath = Path.Combine(_temporaryDirectory, "index.html");
        await File.WriteAllTextAsync(indexPath, original);
        var installer = CreateInstaller(enabled: true);

        await installer.StartAsync(CancellationToken.None);

        Assert.False(installer.Current.Installed);
        Assert.Equal("unsupported_index", installer.Current.Code);
        Assert.Equal(original, await File.ReadAllTextAsync(indexPath));
        Assert.False(File.Exists(indexPath + ".jellyfin-subscriptions.original"));
        Assert.False(File.Exists(indexPath + ".jellyfin-subscriptions.tmp"));
    }

    [Fact]
    public async Task StartAsync_DoesNotTrustMarkerInUnknownIndex()
    {
        var indexPath = Path.Combine(_temporaryDirectory, "index.html");
        await File.WriteAllTextAsync(
            indexPath,
            $"<html><body><script {WebEnhancerInstaller.MarkerAttribute}></script></body></html>");
        var installer = CreateInstaller(enabled: true);

        await installer.StartAsync(CancellationToken.None);

        Assert.False(installer.Current.Installed);
        Assert.Equal("unsupported_index", installer.Current.Code);
    }

    [Fact]
    public async Task StartAsync_InstallsAndRestoresAnExactProfile()
    {
        const string original = "<html><body>original</body></html>";
        var patched = Patch(original);
        var indexPath = Path.Combine(_temporaryDirectory, "index.html");
        await File.WriteAllTextAsync(indexPath, original);
        var installer = CreateInstaller(
            enabled: true,
            supportedIndexSha256: ComputeSha256(original),
            supportedPatchedIndexSha256: ComputeSha256(patched));

        await installer.StartAsync(CancellationToken.None);
        var restored = await installer.PrepareUninstallAsync(CancellationToken.None);

        Assert.Equal("restored", restored.Code);
        Assert.Equal(original, await File.ReadAllTextAsync(indexPath));
        Assert.Equal(original, await File.ReadAllTextAsync(indexPath + ".jellyfin-subscriptions.original"));
    }

    [Fact]
    public async Task StartAsync_RotatesKnownBackupAfterSupportedJellyfinWebUpgrade()
    {
        const string oldOriginal = "<html><body>old host</body></html>";
        const string newOriginal = "<html><body>new host</body></html>";
        var newPatched = Patch(newOriginal);
        var indexPath = Path.Combine(_temporaryDirectory, "index.html");
        var backupPath = indexPath + ".jellyfin-subscriptions.original";
        await File.WriteAllTextAsync(indexPath, newOriginal);
        await File.WriteAllTextAsync(backupPath, oldOriginal);
        var provider = new StubConfigurationProvider { Current = CreateOptions(enabled: true) };
        var profiles = new WebEnhancerCompatibilityProfile[]
        {
            new("old", ComputeSha256(oldOriginal), ComputeSha256(Patch(oldOriginal))),
            new("new", ComputeSha256(newOriginal), ComputeSha256(newPatched))
        };
        var installer = new WebEnhancerInstaller(
            provider,
            NullLogger<WebEnhancerInstaller>.Instance,
            new TestWebEnhancerLifecycleEvents(),
            profiles);

        await installer.StartAsync(CancellationToken.None);

        Assert.True(installer.Current.Installed);
        Assert.Equal(newPatched, await File.ReadAllTextAsync(indexPath));
        Assert.Equal(newOriginal, await File.ReadAllTextAsync(backupPath));
    }

    [Fact]
    public async Task StartAsync_WhenDisabled_ReportsMissingIndex()
    {
        var installer = CreateInstaller(enabled: false);

        await installer.StartAsync(CancellationToken.None);

        Assert.False(installer.Current.Installed);
        Assert.Equal("restore_index_not_found", installer.Current.Code);
    }

    [Fact]
    public async Task StartAsync_WhenDisabled_RestoresOnlyVerifiedBackup()
    {
        const string original = "<html><body>original</body></html>";
        const string patched = "<html><body>patched</body></html>";
        var indexPath = Path.Combine(_temporaryDirectory, "index.html");
        await File.WriteAllTextAsync(indexPath, patched);
        await File.WriteAllTextAsync(indexPath + ".jellyfin-subscriptions.original", original);
        var installer = CreateInstaller(
            enabled: false,
            supportedIndexSha256: ComputeSha256(original),
            supportedPatchedIndexSha256: ComputeSha256(patched));

        await installer.StartAsync(CancellationToken.None);

        Assert.False(installer.Current.Installed);
        Assert.Equal("restored", installer.Current.Code);
        Assert.Equal(original, await File.ReadAllTextAsync(indexPath));
        Assert.False(File.Exists(indexPath + ".jellyfin-subscriptions.restore.tmp"));
    }

    [Fact]
    public async Task StartAsync_WhenDisabled_DoesNotOverwriteModifiedIndex()
    {
        const string original = "<html><body>original</body></html>";
        const string expectedPatched = "<html><body>patched</body></html>";
        const string modified = "<html><body>modified by another component</body></html>";
        var indexPath = Path.Combine(_temporaryDirectory, "index.html");
        await File.WriteAllTextAsync(indexPath, modified);
        await File.WriteAllTextAsync(indexPath + ".jellyfin-subscriptions.original", original);
        var installer = CreateInstaller(
            enabled: false,
            supportedIndexSha256: ComputeSha256(original),
            supportedPatchedIndexSha256: ComputeSha256(expectedPatched));

        await installer.StartAsync(CancellationToken.None);

        Assert.Equal("restore_blocked_modified_index", installer.Current.Code);
        Assert.Equal(modified, await File.ReadAllTextAsync(indexPath));
    }

    [Fact]
    public async Task StartAsync_WhenDisabled_DoesNotUseInvalidBackup()
    {
        const string original = "<html><body>original</body></html>";
        const string patched = "<html><body>patched</body></html>";
        var indexPath = Path.Combine(_temporaryDirectory, "index.html");
        await File.WriteAllTextAsync(indexPath, patched);
        await File.WriteAllTextAsync(indexPath + ".jellyfin-subscriptions.original", "not the original");
        var installer = CreateInstaller(
            enabled: false,
            supportedIndexSha256: ComputeSha256(original),
            supportedPatchedIndexSha256: ComputeSha256(patched));

        await installer.StartAsync(CancellationToken.None);

        Assert.Equal("restore_blocked_invalid_backup", installer.Current.Code);
        Assert.Equal(patched, await File.ReadAllTextAsync(indexPath));
    }

    [Fact]
    public async Task ConfigurationChanged_FromEnabledToDisabled_RestoresVerifiedBackup()
    {
        const string original = "<html><body>original</body></html>";
        var patched = $"<html><body><script {WebEnhancerInstaller.MarkerAttribute}></script></body></html>";
        var indexPath = Path.Combine(_temporaryDirectory, "index.html");
        await File.WriteAllTextAsync(indexPath, patched);
        await File.WriteAllTextAsync(indexPath + ".jellyfin-subscriptions.original", original);
        var provider = new StubConfigurationProvider { Current = CreateOptions(enabled: true) };
        var lifecycleEvents = new TestWebEnhancerLifecycleEvents();
        var installer = new WebEnhancerInstaller(
            provider,
            NullLogger<WebEnhancerInstaller>.Instance,
            lifecycleEvents,
            ComputeSha256(original),
            ComputeSha256(patched));
        await installer.StartAsync(CancellationToken.None);
        Assert.True(installer.Current.Installed);

        provider.Current = provider.Current! with { EnableWebEnhancer = false };
        lifecycleEvents.RaiseConfigurationChanged();
        await WaitForStateAsync(installer, "restored");

        Assert.Equal(original, await File.ReadAllTextAsync(indexPath));
        await installer.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task RestoreRequested_WhileEnabled_RestoresVerifiedBackupSynchronously()
    {
        const string original = "<html><body>original</body></html>";
        var patched = $"<html><body><script {WebEnhancerInstaller.MarkerAttribute}></script></body></html>";
        var indexPath = Path.Combine(_temporaryDirectory, "index.html");
        await File.WriteAllTextAsync(indexPath, patched);
        await File.WriteAllTextAsync(indexPath + ".jellyfin-subscriptions.original", original);
        var provider = new StubConfigurationProvider { Current = CreateOptions(enabled: true) };
        var lifecycleEvents = new TestWebEnhancerLifecycleEvents();
        var installer = new WebEnhancerInstaller(
            provider,
            NullLogger<WebEnhancerInstaller>.Instance,
            lifecycleEvents,
            ComputeSha256(original),
            ComputeSha256(patched));
        await installer.StartAsync(CancellationToken.None);

        lifecycleEvents.RaiseRestoreRequested();

        Assert.Equal("restored", installer.Current.Code);
        Assert.Equal(original, await File.ReadAllTextAsync(indexPath));
        await installer.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task PrepareUninstallAsync_RestoresVerifiedBackupAndIsIdempotent()
    {
        const string original = "<html><body>original</body></html>";
        const string patched = "<html><body>patched</body></html>";
        var indexPath = Path.Combine(_temporaryDirectory, "index.html");
        await File.WriteAllTextAsync(indexPath, patched);
        await File.WriteAllTextAsync(indexPath + ".jellyfin-subscriptions.original", original);
        var installer = CreateInstaller(
            enabled: true,
            supportedIndexSha256: ComputeSha256(original),
            supportedPatchedIndexSha256: ComputeSha256(patched));

        var restored = await installer.PrepareUninstallAsync(CancellationToken.None);
        var repeated = await installer.PrepareUninstallAsync(CancellationToken.None);

        Assert.Equal("restored", restored.Code);
        Assert.Equal("already_restored", repeated.Code);
        Assert.Equal(original, await File.ReadAllTextAsync(indexPath));
    }

    [Fact]
    public async Task PrepareUninstallAsync_BlocksWhenBackupIsMissing()
    {
        const string original = "<html><body>original</body></html>";
        const string patched = "<html><body>patched</body></html>";
        var indexPath = Path.Combine(_temporaryDirectory, "index.html");
        await File.WriteAllTextAsync(indexPath, patched);
        var installer = CreateInstaller(
            enabled: true,
            supportedIndexSha256: ComputeSha256(original),
            supportedPatchedIndexSha256: ComputeSha256(patched));

        var result = await installer.PrepareUninstallAsync(CancellationToken.None);

        Assert.Equal("restore_backup_not_found", result.Code);
        Assert.Equal(patched, await File.ReadAllTextAsync(indexPath));
    }

    [Fact]
    public async Task PrepareUninstallAsync_BlocksWhenIndexWasModifiedByAnotherComponent()
    {
        const string original = "<html><body>original</body></html>";
        const string expectedPatched = "<html><body>patched</body></html>";
        const string modified = "<html><body>third-party change</body></html>";
        var indexPath = Path.Combine(_temporaryDirectory, "index.html");
        await File.WriteAllTextAsync(indexPath, modified);
        await File.WriteAllTextAsync(indexPath + ".jellyfin-subscriptions.original", original);
        var installer = CreateInstaller(
            enabled: true,
            supportedIndexSha256: ComputeSha256(original),
            supportedPatchedIndexSha256: ComputeSha256(expectedPatched));

        var result = await installer.PrepareUninstallAsync(CancellationToken.None);

        Assert.Equal("restore_blocked_modified_index", result.Code);
        Assert.Equal(modified, await File.ReadAllTextAsync(indexPath));
    }

    [Fact]
    public async Task PrepareUninstallAsync_BlocksWhenBackupHashIsInvalid()
    {
        const string original = "<html><body>original</body></html>";
        const string patched = "<html><body>patched</body></html>";
        var indexPath = Path.Combine(_temporaryDirectory, "index.html");
        await File.WriteAllTextAsync(indexPath, patched);
        await File.WriteAllTextAsync(indexPath + ".jellyfin-subscriptions.original", "invalid backup");
        var installer = CreateInstaller(
            enabled: true,
            supportedIndexSha256: ComputeSha256(original),
            supportedPatchedIndexSha256: ComputeSha256(patched));

        var result = await installer.PrepareUninstallAsync(CancellationToken.None);

        Assert.Equal("restore_blocked_invalid_backup", result.Code);
        Assert.Equal(patched, await File.ReadAllTextAsync(indexPath));
    }

    public void Dispose()
    {
        Directory.Delete(_temporaryDirectory, recursive: true);
    }

    private WebEnhancerInstaller CreateInstaller(
        bool enabled,
        string? supportedIndexSha256 = null,
        string? supportedPatchedIndexSha256 = null)
    {
        var provider = new StubConfigurationProvider { Current = CreateOptions(enabled) };
        return supportedIndexSha256 is not null && supportedPatchedIndexSha256 is not null
            ? new WebEnhancerInstaller(
                provider,
                NullLogger<WebEnhancerInstaller>.Instance,
                supportedIndexSha256,
                supportedPatchedIndexSha256)
            : new WebEnhancerInstaller(provider, NullLogger<WebEnhancerInstaller>.Instance);
    }

    private static string ComputeSha256(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static string Patch(string original)
    {
        const string closingBody = "</body>";
        const string scriptTag = "<script defer=\"defer\" src=\"../Subscriptions/Enhancer.js?v=0.1.0.0\" "
            + WebEnhancerInstaller.MarkerAttribute + "></script>";
        return original.Insert(original.LastIndexOf(closingBody, StringComparison.OrdinalIgnoreCase), scriptTag);
    }

    private SubscriptionRuntimeOptions CreateOptions(bool enabled) => new()
    {
        Enabled = true,
        AllowAllAuthorizedUsers = true,
        AllowedUserIds = [],
        AllowedTargetTypes = [SubscriptionTargetType.Library],
        AllowedProviders = [],
        MetadataDelaySeconds = 0,
        MaxMetadataAttempts = 1,
        BatchWindowSeconds = 0,
        MaxDeliveryAttempts = 1,
        MaxSubscriptionsPerUser = 1,
        EnableWebEnhancer = enabled,
        WebRootPath = _temporaryDirectory
    };

    private static async Task WaitForStateAsync(WebEnhancerInstaller installer, string expectedCode)
    {
        for (var attempt = 0; attempt < 100 && installer.Current.Code != expectedCode; attempt++)
        {
            await Task.Delay(10);
        }

        Assert.Equal(expectedCode, installer.Current.Code);
    }

    private sealed class StubConfigurationProvider : ISubscriptionConfigurationProvider
    {
        public SubscriptionRuntimeOptions? Current { get; set; }
    }

    private sealed class TestWebEnhancerLifecycleEvents : IWebEnhancerLifecycleEvents
    {
        public event Action? ConfigurationChanged;

        public event Action? RestoreRequested;

        public void RaiseConfigurationChanged() => ConfigurationChanged?.Invoke();

        public void RaiseRestoreRequested() => RestoreRequested?.Invoke();
    }
}
