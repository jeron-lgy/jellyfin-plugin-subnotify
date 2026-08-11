using System.Security.Cryptography;
using Jellyfin.Plugin.Subscriptions.Data;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class SubNotifyDataProtectionProviderTests : IDisposable
{
    private readonly string _temporaryDataPath = Path.Combine(
        Path.GetTempPath(),
        "jfs-data-protection-tests-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Constructor_CreatesKeyRingBelowPluginDataDirectory()
    {
        var provider = CreateProvider();

        var expected = Path.Combine(
            _temporaryDataPath,
            "jellyfin-subscriptions",
            SubNotifyDataProtectionProvider.KeyRingDirectoryName);
        Assert.Equal(Path.GetFullPath(expected), provider.KeyRingPath);
        Assert.True(Directory.Exists(expected));
    }

    [Fact]
    public void NewProviderInstance_WithSameDataPath_DecryptsExistingValue()
    {
        var firstProtector = CreateChannelProtector(CreateProvider());
        var protectedValue = firstProtector.Protect("https://example.invalid/secret");

        var restartedProtector = CreateChannelProtector(CreateProvider());

        Assert.Equal("https://example.invalid/secret", restartedProtector.Unprotect(protectedValue));
    }

    [Fact]
    public void MissingKeyRing_FailsClosedForPreviouslyProtectedValue()
    {
        var provider = CreateProvider();
        var protectedValue = CreateChannelProtector(provider).Protect("secret-value");
        Directory.Delete(provider.KeyRingPath, recursive: true);

        var replacementProtector = CreateChannelProtector(CreateProvider());

        Assert.Throws<CryptographicException>(() => replacementProtector.Unprotect(protectedValue));
    }

    [Fact]
    public void CorruptKeyRing_FailsClosedForPreviouslyProtectedValue()
    {
        var provider = CreateProvider();
        var protectedValue = CreateChannelProtector(provider).Protect("secret-value");
        var keyFile = Assert.Single(Directory.GetFiles(provider.KeyRingPath, "*.xml"));
        File.WriteAllText(keyFile, "not a data protection key");

        var replacementProtector = CreateChannelProtector(CreateProvider());

        Assert.ThrowsAny<Exception>(() => replacementProtector.Unprotect(protectedValue));
    }

    [Fact]
    public void ChannelAndProviderPurposes_AreIsolated()
    {
        var provider = CreateProvider();
        var channelProtector = CreateChannelProtector(provider);
        var integrationProtector = new DataProtectionProviderIntegrationConfigProtector(
            provider,
            NullLogger<DataProtectionProviderIntegrationConfigProtector>.Instance);
        var protectedValue = channelProtector.Protect("secret-value");

        Assert.Throws<CryptographicException>(() => integrationProtector.Unprotect(protectedValue));
    }

    public void Dispose()
    {
        if (Directory.Exists(_temporaryDataPath))
        {
            Directory.Delete(_temporaryDataPath, recursive: true);
        }
    }

    private SubNotifyDataProtectionProvider CreateProvider() => new(
        _temporaryDataPath,
        NullLogger<SubNotifyDataProtectionProvider>.Instance);

    private static DataProtectionChannelConfigProtector CreateChannelProtector(
        ISubNotifyDataProtectionProvider provider) => new(
            provider,
            NullLogger<DataProtectionChannelConfigProtector>.Instance);
}
