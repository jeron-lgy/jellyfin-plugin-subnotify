using Jellyfin.Plugin.Subscriptions.Api;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class ApiDtoTests
{
    [Theory]
    [InlineData(typeof(CreateSubscriptionRequest))]
    [InlineData(typeof(UpdateSubscriptionRequest))]
    [InlineData(typeof(SetSubscriptionChannelsRequest))]
    [InlineData(typeof(SubscriptionResponse))]
    [InlineData(typeof(CreateNotificationChannelRequest))]
    [InlineData(typeof(UpdateNotificationChannelRequest))]
    [InlineData(typeof(NotificationChannelResponse))]
    [InlineData(typeof(ApplyChannelToSubscriptionsResponse))]
    [InlineData(typeof(BeginNotificationChannelSetupRequest))]
    [InlineData(typeof(NotificationChannelSetupSessionResponse))]
    [InlineData(typeof(NotificationChannelSetupPollResponse))]
    [InlineData(typeof(ProvisionNtfyChannelRequest))]
    [InlineData(typeof(NtfyChannelProvisioningResponse))]
    [InlineData(typeof(DeliveryHistoryResponse))]
    public void UserFacingDtos_DoNotExposeOrAcceptUserId(Type dtoType)
    {
        Assert.DoesNotContain(
            dtoType.GetProperties(),
            property => property.Name.Equals("UserId", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ChannelResponse_DoesNotExposeProtectedOrPlaintextConfiguration()
    {
        var propertyNames = typeof(NotificationChannelResponse)
            .GetProperties()
            .Select(property => property.Name)
            .ToArray();

        Assert.DoesNotContain("Configuration", propertyNames);
        Assert.DoesNotContain("ProtectedConfig", propertyNames);
    }

    [Fact]
    public void WxPusherIntegrationResponse_DoesNotExposeAppToken()
    {
        var propertyNames = typeof(WxPusherIntegrationResponse)
            .GetProperties()
            .Select(property => property.Name)
            .ToArray();

        Assert.DoesNotContain("AppToken", propertyNames);
        Assert.Contains("ConfigHint", propertyNames);
    }

    [Fact]
    public void NtfyIntegrationResponse_ExposesAccessTokenToElevatedAdminUi()
    {
        var propertyNames = typeof(NtfyIntegrationResponse)
            .GetProperties()
            .Select(property => property.Name)
            .ToArray();

        Assert.Contains("AccessToken", propertyNames);
        Assert.Contains("BaseUrl", propertyNames);
        Assert.Contains("AndroidDownloadUrl", propertyNames);
        Assert.Contains("IosDownloadUrl", propertyNames);
        Assert.Contains("ConfigHint", propertyNames);
    }
}
