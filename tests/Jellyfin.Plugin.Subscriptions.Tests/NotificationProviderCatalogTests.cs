using Jellyfin.Plugin.Subscriptions.Domain;
using Jellyfin.Plugin.Subscriptions.Providers;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class NotificationProviderCatalogTests
{
    [Fact]
    public void GetAll_ExposesTheActiveProviderScopeAndPairingCapability()
    {
        var catalog = new NotificationProviderCatalog(
        [
            new StubProvider("generic_webhook"),
            new StubProvider("feishu_webhook"),
            new StubProvider("serverchan"),
            new StubProvider("pushplus"),
            new StubProvider("wxpusher"),
            new StubProvider("ntfy")
        ]);

        var providers = catalog.GetAll();

        Assert.Equal(
            ["ntfy", "wxpusher", "serverchan", "pushplus", "feishu_webhook", "generic_webhook"],
            providers.Select(provider => provider.Key));
        Assert.All(providers, provider => Assert.True(provider.Implemented));
        var wxPusher = providers.Single(provider => provider.Key == "wxpusher");
        Assert.Equal("qr_pairing", wxPusher.SetupKind);
        Assert.True(wxPusher.RequiresAdminConfiguration);
        Assert.Empty(wxPusher.ConfigurationFields ?? []);
        var ntfy = providers.Single(provider => provider.Key == "ntfy");
        Assert.Equal("topic_provisioning", ntfy.SetupKind);
        Assert.True(ntfy.RequiresAdminConfiguration);
        Assert.Empty(ntfy.ConfigurationFields ?? []);
        Assert.All(
            providers.Where(provider => provider.SetupKind == "form"),
            provider => Assert.NotEmpty(provider.ConfigurationFields ?? []));
    }

    [Fact]
    public void GetAll_ReportsImplementationStateFromRegisteredProviders()
    {
        var catalog = new NotificationProviderCatalog([new StubProvider("serverchan")]);

        var providers = catalog.GetAll();

        Assert.True(providers.Single(provider => provider.Key == "serverchan").Implemented);
        Assert.False(providers.Single(provider => provider.Key == "pushplus").Implemented);
    }

    private sealed class StubProvider(string key) : INotificationProvider
    {
        public string Key { get; } = key;

        public Task SendAsync(
            ComposedNotification notification,
            IReadOnlyDictionary<string, string> protectedConfiguration,
            CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
