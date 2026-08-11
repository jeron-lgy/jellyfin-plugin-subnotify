using MediaBrowser.Common.Configuration;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Subscriptions.Data;

/// <summary>Owns the persistent Data Protection key ring used only by Jellyfin SubNotify.</summary>
public sealed class SubNotifyDataProtectionProvider : ISubNotifyDataProtectionProvider
{
    internal const string ApplicationName = "Jellyfin.SubNotify.f171de1e-4bc4-4e12-9f95-4579284c5095";
    internal const string KeyRingDirectoryName = "data-protection-keys";
    private readonly IDataProtectionProvider _provider;

    /// <summary>Initializes the provider below Jellyfin's persistent data path.</summary>
    public SubNotifyDataProtectionProvider(
        IApplicationPaths applicationPaths,
        ILogger<SubNotifyDataProtectionProvider> logger)
        : this(applicationPaths.DataPath, logger)
    {
    }

    internal SubNotifyDataProtectionProvider(
        string dataPath,
        ILogger<SubNotifyDataProtectionProvider> logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataPath);
        ArgumentNullException.ThrowIfNull(logger);

        KeyRingPath = Path.GetFullPath(Path.Combine(
            dataPath,
            "jellyfin-subscriptions",
            KeyRingDirectoryName));

        try
        {
            Directory.CreateDirectory(KeyRingPath);
            _provider = DataProtectionProvider.Create(
                new DirectoryInfo(KeyRingPath),
                builder => builder.SetApplicationName(ApplicationName));
            logger.LogInformation(
                "Jellyfin SubNotify Data Protection key ring is ready at {KeyRingPath}",
                KeyRingPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogError(
                "Jellyfin SubNotify could not initialize its Data Protection key ring; operation denied. Exception type: {ExceptionType}",
                exception.GetType().Name);
            throw new InvalidOperationException(
                "Jellyfin SubNotify could not initialize its persistent key ring.",
                exception);
        }
    }

    /// <inheritdoc />
    public string KeyRingPath { get; }

    /// <inheritdoc />
    public IDataProtector CreateProtector(string purpose) => _provider.CreateProtector(purpose);
}
