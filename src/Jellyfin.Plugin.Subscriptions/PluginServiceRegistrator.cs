using Jellyfin.Plugin.Subscriptions.Configuration;
using Jellyfin.Plugin.Subscriptions.Core;
using Jellyfin.Plugin.Subscriptions.Data;
using Jellyfin.Plugin.Subscriptions.Events;
using Jellyfin.Plugin.Subscriptions.Providers;
using Jellyfin.Plugin.Subscriptions.Web;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.Subscriptions;

/// <summary>Registers plugin services in Jellyfin's dependency injection container.</summary>
public sealed class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<ISubscriptionDbConnectionFactory, SqliteSubscriptionDbConnectionFactory>();
        serviceCollection.AddSingleton<ISubscriptionRepository, SqliteSubscriptionRepository>();
        serviceCollection.AddSingleton<INotificationChannelRepository, SqliteNotificationChannelRepository>();
        serviceCollection.AddSingleton<IProviderIntegrationRepository, SqliteProviderIntegrationRepository>();
        serviceCollection.AddSingleton<IDeliveryRepository, SqliteDeliveryRepository>();
        serviceCollection.AddSingleton<ISubscriptionDiagnosticsRepository, SqliteSubscriptionDiagnosticsRepository>();
        serviceCollection.AddSingleton<ISubNotifyDataProtectionProvider, SubNotifyDataProtectionProvider>();
        serviceCollection.AddSingleton<IChannelConfigProtector, DataProtectionChannelConfigProtector>();
        serviceCollection.AddSingleton<IProviderIntegrationConfigProtector, DataProtectionProviderIntegrationConfigProtector>();
        serviceCollection.AddSingleton<IJellyfinMediaAccessQuery, JellyfinMediaAccessQuery>();
        serviceCollection.AddSingleton<IUserMediaAccessPolicy, JellyfinUserMediaAccessPolicy>();
        serviceCollection.AddSingleton<ISubscriptionConfigurationProvider, PluginSubscriptionConfigurationProvider>();

        serviceCollection.AddSingleton<IRuleMatcher, RuleMatcher>();
        serviceCollection.AddSingleton<IMetadataResolver, JellyfinMetadataResolver>();
        serviceCollection.AddSingleton<IAggregationKeyFactory, AggregationKeyFactory>();
        serviceCollection.AddSingleton<INotificationComposer, NotificationComposer>();
        serviceCollection.AddSingleton<IWebhookHttpSender, SafeWebhookHttpSender>();
        serviceCollection.AddSingleton<WxPusherIntegrationService>();
        serviceCollection.AddSingleton<IWxPusherIntegrationService>(
            provider => provider.GetRequiredService<WxPusherIntegrationService>());
        serviceCollection.AddSingleton<IProviderAvailabilityProbe>(
            provider => provider.GetRequiredService<WxPusherIntegrationService>());
        serviceCollection.AddSingleton<NtfyIntegrationService>();
        serviceCollection.AddSingleton<INtfyIntegrationService>(
            provider => provider.GetRequiredService<NtfyIntegrationService>());
        serviceCollection.AddSingleton<IProviderAvailabilityProbe>(
            provider => provider.GetRequiredService<NtfyIntegrationService>());
        serviceCollection.AddSingleton<INtfyChannelProvisioningService, NtfyChannelProvisioningService>();
        serviceCollection.AddSingleton<IWxPusherRateGate, WxPusherRateGate>();
        serviceCollection.AddSingleton<IWxPusherApiClient, WxPusherApiClient>();
        serviceCollection.AddSingleton<INotificationChannelSetupHandler, WxPusherChannelSetupHandler>();
        serviceCollection.AddSingleton<INotificationProvider, GenericWebhookNotificationProvider>();
        serviceCollection.AddSingleton<INotificationProvider, FeishuWebhookNotificationProvider>();
        serviceCollection.AddSingleton<INotificationProvider, ServerChanNotificationProvider>();
        serviceCollection.AddSingleton<INotificationProvider, PushPlusNotificationProvider>();
        serviceCollection.AddSingleton<INotificationProvider, WxPusherNotificationProvider>();
        serviceCollection.AddSingleton<INotificationProvider, NtfyNotificationProvider>();
        serviceCollection.AddSingleton<INotificationProviderCatalog, NotificationProviderCatalog>();

        serviceCollection.AddSingleton<IEventQueue, SqliteEventQueue>();
        serviceCollection.AddSingleton(TimeProvider.System);
        serviceCollection.AddSingleton<IQueuedMediaHandler, SubscriptionPipelineHandler>();
        serviceCollection.AddSingleton<IDeliveryDispatcher, DeliveryDispatcher>();
        serviceCollection.AddSingleton<IWebEnhancerLifecycleEvents, PluginWebEnhancerLifecycleEvents>();
        serviceCollection.AddSingleton<WebEnhancerInstaller>();
        serviceCollection.AddSingleton<IWebEnhancerStatus>(
            provider => provider.GetRequiredService<WebEnhancerInstaller>());
        serviceCollection.AddSingleton<IWebEnhancerManager>(
            provider => provider.GetRequiredService<WebEnhancerInstaller>());

        serviceCollection.AddHostedService<DatabaseInitializer>();
        serviceCollection.AddHostedService<ItemAddedEventCollector>();
        serviceCollection.AddHostedService<DelayedEventWorker>();
        serviceCollection.AddHostedService<DeliveryDispatchWorker>();
        serviceCollection.AddHostedService(
            provider => provider.GetRequiredService<WebEnhancerInstaller>());
    }
}
