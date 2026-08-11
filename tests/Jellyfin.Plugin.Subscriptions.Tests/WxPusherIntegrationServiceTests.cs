using System.Security.Cryptography;
using System.Text;
using Jellyfin.Plugin.Subscriptions.Data;
using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Providers;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class WxPusherIntegrationServiceTests
{
    [Fact]
    public async Task Configure_StoresOnlyProtectedTokenAndReturnsOnlyHint()
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var repository = new SqliteProviderIntegrationRepository(database);
        var service = new WxPusherIntegrationService(
            repository,
            new Base64Protector(),
            new FixedTimeProvider(DateTimeOffset.Parse("2026-08-10T00:00:00Z")));

        var status = await service.ConfigureAsync(" AT_abcdefgh12345678 ", CancellationToken.None);
        var persisted = await repository.GetAsync("WXPUSHER", CancellationToken.None);

        Assert.True(status.Configured);
        Assert.True(status.Enabled);
        Assert.Equal("AT_····5678", status.ConfigHint);
        Assert.NotNull(persisted);
        Assert.DoesNotContain("AT_abcdefgh12345678", persisted.ProtectedConfig, StringComparison.Ordinal);
        Assert.Equal("AT_abcdefgh12345678", await service.GetAppTokenAsync(CancellationToken.None));
        Assert.True(await service.DeleteAsync(CancellationToken.None));
        Assert.Null(await service.GetAppTokenAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-token")]
    [InlineData("AT_short")]
    [InlineData("AT_token with spaces")]
    public async Task Configure_RejectsMalformedAppToken(string value)
    {
        await using var database = new SqliteTestDatabase();
        await database.InitializeAsync();
        var service = new WxPusherIntegrationService(
            new SqliteProviderIntegrationRepository(database),
            new Base64Protector(),
            TimeProvider.System);

        await Assert.ThrowsAsync<ArgumentException>(() => service.ConfigureAsync(value, CancellationToken.None));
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
                Provider = "wxpusher",
                ProtectedConfig = "unreadable",
                ConfigHint = "AT_····5678",
                Enabled = true,
                CreatedAt = DateTimeOffset.Parse("2026-08-10T00:00:00Z"),
                UpdatedAt = DateTimeOffset.Parse("2026-08-10T00:00:00Z")
            },
            CancellationToken.None);
        var service = new WxPusherIntegrationService(repository, new ThrowingProtector(), TimeProvider.System);

        var status = await service.GetStatusAsync(CancellationToken.None);

        Assert.False(status.Configured);
        Assert.False(status.Enabled);
        Assert.Null(status.ConfigHint);
        Assert.Null(await service.GetAppTokenAsync(CancellationToken.None));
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
