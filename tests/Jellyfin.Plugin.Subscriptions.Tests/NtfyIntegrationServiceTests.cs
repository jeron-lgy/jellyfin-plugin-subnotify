using System.Security.Cryptography;
using System.Text;
using Jellyfin.Plugin.Subscriptions.Data;
using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Providers;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class NtfyIntegrationServiceTests
{
    private const string Token = "tk_abcdefghijklmnopqrstuvwxyz123";

    [Fact]
    public async Task Configure_NormalizesOriginAndStoresOnlyProtectedConfiguration()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var repository = new SqliteProviderIntegrationRepository(database);
        var service = new NtfyIntegrationService(
            repository,
            new Base64Protector(),
            new FixedTimeProvider(DateTimeOffset.Parse("2026-08-10T00:00:00Z")));

        var status = await service.ConfigureAsync(
            " https://push.example.com ",
            Token,
            "https://downloads.example.com/ntfy.apk",
            "https://apps.apple.com/cn/app/ntfy/id1625396347",
            CancellationToken.None);
        var persisted = await repository.GetAsync("NTFY", CancellationToken.None);
        var configuration = await service.GetConfigurationAsync(CancellationToken.None);

        Assert.True(status.Configured);
        Assert.Equal("https://push.example.com/", status.BaseUrl);
        Assert.Equal("push.example.com · tk_····z123", status.ConfigHint);
        Assert.NotNull(persisted);
        Assert.DoesNotContain(Token, persisted.ProtectedConfig, StringComparison.Ordinal);
        Assert.Equal(new Uri("https://push.example.com/"), configuration!.BaseUrl);
        Assert.Equal(Token, configuration.AccessToken);
        Assert.Equal(new Uri("https://downloads.example.com/ntfy.apk"), configuration.AndroidDownloadUrl);
        Assert.Equal(new Uri("https://apps.apple.com/cn/app/ntfy/id1625396347"), configuration.IosDownloadUrl);
        Assert.True(await service.IsAvailableAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData("http://push.example.com", "tk_abcdefghijklmnopqrstuvwxyz123")]
    [InlineData("https://push.example.com/subpath", "tk_abcdefghijklmnopqrstuvwxyz123")]
    [InlineData("https://user@push.example.com", "tk_abcdefghijklmnopqrstuvwxyz123")]
    [InlineData("https://push.example.com", "not-a-token")]
    public async Task Configure_RejectsUnsafeOriginOrMalformedToken(string baseUrl, string token)
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var service = new NtfyIntegrationService(
            new SqliteProviderIntegrationRepository(database),
            new Base64Protector(),
            TimeProvider.System);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.ConfigureAsync(baseUrl, token, null, null, CancellationToken.None));
    }

    [Fact]
    public async Task Configure_RejectsUnsafeDownloadUrls()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var service = new NtfyIntegrationService(
            new SqliteProviderIntegrationRepository(database),
            new Base64Protector(),
            TimeProvider.System);

        await Assert.ThrowsAsync<ArgumentException>(() => service.ConfigureAsync(
            "https://push.example.com",
            Token,
            "http://downloads.example.com/ntfy.apk",
            null,
            CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ConfigureAsync(
            "https://push.example.com",
            Token,
            null,
            "https://user@apps.example.com/ntfy",
            CancellationToken.None));
    }

    [Fact]
    public async Task ExistingConfiguration_UsesSafeDownloadDefaults()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var repository = new SqliteProviderIntegrationRepository(database);
        var protector = new Base64Protector();
        await repository.UpsertAsync(
            new ProviderIntegration
            {
                Provider = "ntfy",
                ProtectedConfig = protector.Protect("{\"baseUrl\":\"https://push.example.com/\",\"accessToken\":\"tk_abcdefghijklmnopqrstuvwxyz123\"}"),
                ConfigHint = "push.example.com · tk_····z123",
                Enabled = true,
                CreatedAt = DateTimeOffset.Parse("2026-08-10T00:00:00Z"),
                UpdatedAt = DateTimeOffset.Parse("2026-08-10T00:00:00Z")
            },
            CancellationToken.None);
        var service = new NtfyIntegrationService(repository, protector, TimeProvider.System);

        var configuration = await service.GetConfigurationAsync(CancellationToken.None);

        Assert.NotNull(configuration);
        Assert.Equal(
            new Uri("https://push.example.com/download/ntfy-android.apk"),
            configuration.AndroidDownloadUrl);
        Assert.Equal(new Uri(NtfyIntegrationService.DefaultIosDownloadUrl), configuration.IosDownloadUrl);
    }

    [Fact]
    public async Task Status_TreatsUnreadableProtectedConfigurationAsUnavailable()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var repository = new SqliteProviderIntegrationRepository(database);
        await repository.UpsertAsync(
            new ProviderIntegration
            {
                Provider = "ntfy",
                ProtectedConfig = "unreadable",
                ConfigHint = "push.example.com · tk_····z123",
                Enabled = true,
                CreatedAt = DateTimeOffset.Parse("2026-08-10T00:00:00Z"),
                UpdatedAt = DateTimeOffset.Parse("2026-08-10T00:00:00Z")
            },
            CancellationToken.None);
        var service = new NtfyIntegrationService(repository, new ThrowingProtector(), TimeProvider.System);

        var status = await service.GetStatusAsync(CancellationToken.None);

        Assert.False(status.Configured);
        Assert.False(await service.IsAvailableAsync(CancellationToken.None));
        Assert.Null(status.BaseUrl);
        Assert.Null(status.ConfigHint);
    }

    private sealed class Base64Protector : IProviderIntegrationConfigProtector
    {
        public string Protect(string plaintext) => Convert.ToBase64String(Encoding.UTF8.GetBytes(plaintext));

        public string Unprotect(string protectedValue) => Encoding.UTF8.GetString(Convert.FromBase64String(protectedValue));
    }

    private sealed class ThrowingProtector : IProviderIntegrationConfigProtector
    {
        public string Protect(string plaintext) => throw new NotSupportedException();

        public string Unprotect(string protectedValue) => throw new CryptographicException("test corruption");
    }

    private sealed class FixedTimeProvider(DateTimeOffset value) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => value;
    }
}
