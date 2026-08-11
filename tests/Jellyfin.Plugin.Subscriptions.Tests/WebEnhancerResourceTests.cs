using Jellyfin.Plugin.Subscriptions.Core;

namespace Jellyfin.Plugin.Subscriptions.Tests;

public sealed class WebEnhancerResourceTests
{
    [Fact]
    public void EmbeddedEnhancer_UsesSafeDomConstructionAndContainsNoCredentialStorageAccess()
    {
        var assembly = typeof(NotificationComposer).Assembly;
        const string resourceName = "Jellyfin.Plugin.Subscriptions.Web.enhancer.js";
        Assert.Contains(resourceName, assembly.GetManifestResourceNames());
        using var stream = Assert.IsAssignableFrom<Stream>(assembly.GetManifestResourceStream(resourceName));
        using var reader = new StreamReader(stream);
        var script = reader.ReadToEnd();

        Assert.Contains("jellyfin-subscriptions-enhancer-root", script, StringComparison.Ordinal);
        Assert.Contains("jfs-action-menu-item", script, StringComparison.Ordinal);
        Assert.Contains("jfs-toggle-subscription", script, StringComparison.Ordinal);
        Assert.Contains("configurationFields", script, StringComparison.Ordinal);
        Assert.Contains("data-provider-field", script, StringComparison.Ordinal);
        Assert.Contains("healthStatus", script, StringComparison.Ordinal);
        Assert.Contains("Subscriptions/Deliveries", script, StringComparison.Ordinal);
        Assert.Contains("Subscriptions/Deliveries?limit=5", script, StringComparison.Ordinal);
        Assert.Contains("offset=${offset}", script, StringComparison.Ordinal);
        Assert.Contains("查看全部", script, StringComparison.Ordinal);
        Assert.Contains("每页 ${DELIVERY_PAGE_SIZE} 条", script, StringComparison.Ordinal);
        Assert.Contains("上一页", script, StringComparison.Ordinal);
        Assert.Contains("下一页", script, StringComparison.Ordinal);
        Assert.True(
            script.IndexOf("panel.append(subscriptionsCard)", StringComparison.Ordinal)
            < script.IndexOf("panel.append(createRecentDeliveryCard())", StringComparison.Ordinal));
        Assert.Contains("重新投递", script, StringComparison.Ordinal);
        Assert.Contains("subscriptionFilter", script, StringComparison.Ordinal);
        Assert.Contains("subscriptionCategoryOf", script, StringComparison.Ordinal);
        Assert.Contains("订阅管理", script, StringComparison.Ordinal);
        Assert.Contains("搜索${categoryLabel}名称或 ID", script, StringComparison.Ordinal);
        Assert.Contains("aria-pressed", script, StringComparison.Ordinal);
        Assert.Contains("暂停${categoryLabel}订阅", script, StringComparison.Ordinal);
        Assert.Contains("reconcileUserSession", script, StringComparison.Ordinal);
        Assert.Contains("unmountForUserChange", script, StringComparison.Ordinal);
        Assert.Contains("取消订阅", script, StringComparison.Ordinal);
        Assert.Contains("效果预览 · 演员订阅命中示例", script, StringComparison.Ordinal);
        Assert.Contains("channelNotificationSourceName", script, StringComparison.Ordinal);
        Assert.Contains("通知名：", script, StringComparison.Ordinal);
        Assert.Contains("我的影院 演员订阅", script, StringComparison.Ordinal);
        Assert.Contains("示例演员上架了《示例影片》", script, StringComparison.Ordinal);
        Assert.Contains("你订阅的演员有新内容上架", script, StringComparison.Ordinal);
        Assert.Contains("jfs-notification-preview", script, StringComparison.Ordinal);
        Assert.Contains("发送测试", script, StringComparison.Ordinal);
        Assert.Contains("jfs-channel-editor-heading", script, StringComparison.Ordinal);
        Assert.Contains("jfs-subscription-editor-heading", script, StringComparison.Ordinal);
        Assert.Contains("renderSubscriptionEditor(row);", script, StringComparison.Ordinal);
        Assert.DoesNotContain("renderSubscriptionEditor(subscriptionsCard);", script, StringComparison.Ordinal);
        Assert.Contains("panelScrollTop", script, StringComparison.Ordinal);
        Assert.Contains("renderedPanel.scrollTop = panelScrollTop", script, StringComparison.Ordinal);
        Assert.Contains("应用到所有已订阅", script, StringComparison.Ordinal);
        Assert.Contains("ApplyToAllSubscriptions", script, StringComparison.Ordinal);
        Assert.Contains("aria-expanded", script, StringComparison.Ordinal);
        Assert.Contains("aria-live", script, StringComparison.Ordinal);
        Assert.True(
            script.IndexOf("renderChannelEditor(channelCard);", StringComparison.Ordinal)
                < script.IndexOf("if (state.channels.length === 0)", StringComparison.Ordinal),
            "Channel editor should render above the channel list.");
        Assert.Contains("标准通知", script, StringComparison.Ordinal);
        Assert.Contains("隐私通知", script, StringComparison.Ordinal);
        Assert.DoesNotContain("高度隐私", script, StringComparison.Ordinal);
        Assert.DoesNotContain("privacy.value = \"2\"", script, StringComparison.Ordinal);
        Assert.Contains("qr_pairing", script, StringComparison.Ordinal);
        Assert.Contains("SetupSessions", script, StringComparison.Ordinal);
        Assert.Contains("生成绑定二维码", script, StringComparison.Ordinal);
        Assert.Contains("androidDownloadUrl", script, StringComparison.Ordinal);
        Assert.Contains("iosDownloadUrl", script, StringComparison.Ordinal);
        Assert.Contains("下载 Android APK", script, StringComparison.Ordinal);
        Assert.Contains("打开 App Store", script, StringComparison.Ordinal);
        Assert.Contains("（推荐 · 配置最简单）", script, StringComparison.Ordinal);
        Assert.Contains("推荐新手使用", script, StringComparison.Ordinal);
        Assert.Contains("无需申请第三方账号、Token", script, StringComparison.Ordinal);
        Assert.Contains("推荐渠道", script, StringComparison.Ordinal);
        Assert.Contains("jfs-badge-recommended", script, StringComparison.Ordinal);
        Assert.Contains("safeHttpsUrl", script, StringComparison.Ordinal);
        Assert.Contains("Math.max(10", script, StringComparison.Ordinal);
        Assert.Contains("保存后请以渠道卡片上的等级徽标为准", script, StringComparison.Ordinal);
        Assert.DoesNotContain("jfs-fab", script, StringComparison.Ordinal);
        Assert.Contains("textContent", script, StringComparison.Ordinal);
        Assert.DoesNotContain("innerHTML", script, StringComparison.Ordinal);
        Assert.DoesNotContain("document.write", script, StringComparison.Ordinal);
        Assert.DoesNotContain("localStorage", script, StringComparison.Ordinal);
        Assert.DoesNotContain("document.cookie", script, StringComparison.Ordinal);
        Assert.DoesNotContain("eval(", script, StringComparison.Ordinal);
    }

    [Fact]
    public void EmbeddedConfigurationPage_AvoidsJellyfinTemplatePlaceholderSyntax()
    {
        var assembly = typeof(NotificationComposer).Assembly;
        const string resourceName = "Jellyfin.Plugin.Subscriptions.Configuration.configPage.html";
        Assert.Contains(resourceName, assembly.GetManifestResourceNames());
        using var stream = Assert.IsAssignableFrom<Stream>(assembly.GetManifestResourceStream(resourceName));
        using var reader = new StreamReader(stream);
        var page = reader.ReadToEnd();

        Assert.Contains("Subscriptions/Admin/Diagnostics", page, StringComparison.Ordinal);
        Assert.Contains("Jellyfin SubNotify", page, StringComparison.Ordinal);
        Assert.Contains("订阅通知增强", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Jellyfin Subscription</", page, StringComparison.Ordinal);
        Assert.Contains("Subscriptions/Admin/WebEnhancer/PrepareUninstall", page, StringComparison.Ordinal);
        Assert.Contains("已恢复，可以安全卸载", page, StringComparison.Ordinal);
        Assert.Contains("无需恢复，可以安全卸载", page, StringComparison.Ordinal);
        Assert.Contains("restore_backup_not_found", page, StringComparison.Ordinal);
        Assert.Contains("restore_blocked_invalid_backup", page, StringComparison.Ordinal);
        Assert.Contains("restore_blocked_modified_index", page, StringComparison.Ordinal);
        Assert.Contains("该操作只恢复 Jellyfin Web 的 index.html", page, StringComparison.Ordinal);
        Assert.Contains("updatePluginConfiguration", page, StringComparison.Ordinal);
        Assert.Contains("feishu_webhook", page, StringComparison.Ordinal);
        Assert.Contains("serverchan", page, StringComparison.Ordinal);
        Assert.Contains("pushplus", page, StringComparison.Ordinal);
        Assert.Contains("wxpusher", page, StringComparison.Ordinal);
        Assert.Contains("Subscriptions/Admin/Providers/WxPusher", page, StringComparison.Ordinal);
        Assert.Contains("ntfyAndroidDownloadUrl", page, StringComparison.Ordinal);
        Assert.Contains("ntfyIosDownloadUrl", page, StringComparison.Ordinal);
        Assert.Contains("MaxMetadataAttempts", page, StringComparison.Ordinal);
        Assert.Contains("RecentEvents", page, StringComparison.Ordinal);
        Assert.DoesNotContain("${", page, StringComparison.Ordinal);
        Assert.DoesNotContain("innerHTML", page, StringComparison.Ordinal);
    }

    [Fact]
    public void EmbeddedEnhancer_ShowsAdminConfiguredProvidersInsteadOfSilentlyHidingThem()
    {
        var script = ReadEmbeddedEnhancer();

        Assert.Contains("visibleProviders()", script, StringComparison.Ordinal);
        Assert.Contains("（管理员尚未配置）", script, StringComparison.Ordinal);
        Assert.Contains("控制台 → 插件 → Jellyfin SubNotify", script, StringComparison.Ordinal);
        Assert.Contains("option.disabled = !available", script, StringComparison.Ordinal);
    }

    [Fact]
    public void PublicIdentity_UsesSubNotifyNameAndBetaNotificationText()
    {
        Assert.Equal("Jellyfin SubNotify", Plugin.DisplayName);
        Assert.StartsWith("Jellyfin SubNotify ", NotificationComposer.SafeTestMessage, StringComparison.Ordinal);
    }

    private static string ReadEmbeddedEnhancer()
    {
        var assembly = typeof(NotificationComposer).Assembly;
        const string resourceName = "Jellyfin.Plugin.Subscriptions.Web.enhancer.js";
        Assert.Contains(resourceName, assembly.GetManifestResourceNames());
        using var stream = Assert.IsAssignableFrom<Stream>(assembly.GetManifestResourceStream(resourceName));
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
