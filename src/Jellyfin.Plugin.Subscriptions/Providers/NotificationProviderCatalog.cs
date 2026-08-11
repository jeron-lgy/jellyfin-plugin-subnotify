namespace Jellyfin.Plugin.Subscriptions.Providers;

/// <summary>Lists the active provider contracts independently from their implementation state.</summary>
public interface INotificationProviderCatalog
{
    /// <summary>Gets all providers in the active product scope.</summary>
    IReadOnlyList<NotificationProviderDescriptor> GetAll();

    /// <summary>Resolves an implemented provider by stable key.</summary>
    bool TryGet(string key, out INotificationProvider? provider);
}

/// <summary>The declared provider catalog for the active product scope.</summary>
public sealed class NotificationProviderCatalog : INotificationProviderCatalog
{
    private static readonly IReadOnlyList<NotificationProviderDescriptor> DeclaredProviders =
    [
        new(
            "ntfy",
            "ntfy",
            true,
            false,
            false,
            SetupKind: "topic_provisioning",
            ConfigurationFields: [],
            HelpUrl: "https://docs.ntfy.sh/",
            RequiresAdminConfiguration: true),
        new(
            "wxpusher",
            "WxPusher",
            true,
            false,
            false,
            SetupKind: "qr_pairing",
            ConfigurationFields: [],
            HelpUrl: "https://wxpusher.zjiecode.com/docs/",
            RequiresAdminConfiguration: true),
        new(
            "serverchan",
            "Server酱",
            true,
            true,
            false,
            ConfigurationFields:
            [
                new(
                    "sendKey",
                    "SendKey",
                    "password",
                    true,
                    true,
                    "SCT... 或 sctp...",
                    "支持 Server酱 Turbo 与 Server酱³；凭据只会加密保存，不会回显。")
            ],
            HelpUrl: "https://sct.ftqq.com/docs/getting-started/sendkey/"),
        new(
            "pushplus",
            "PushPlus",
            true,
            true,
            false,
            ConfigurationFields:
            [
                new(
                    "token",
                    "Token",
                    "password",
                    true,
                    true,
                    "PushPlus 用户 Token 或消息 Token",
                    "Token 只会加密保存，不会回显。")
            ],
            HelpUrl: "https://www.pushplus.plus/doc/function/one.html"),
        new(
            "feishu_webhook",
            "飞书 Webhook",
            true,
            false,
            false,
            ConfigurationFields:
            [
                new(
                    "url",
                    "Webhook URL",
                    "url",
                    true,
                    true,
                    "https://open.feishu.cn/open-apis/bot/v2/hook/...",
                    "仅接受飞书官方自定义机器人 HTTPS 地址。")
            ]),
        new(
            "generic_webhook",
            "Generic Webhook",
            true,
            false,
            false,
            ConfigurationFields:
            [
                new(
                    "url",
                    "Webhook URL",
                    "url",
                    true,
                    true,
                    "https://example.com/webhook",
                    "目标必须通过公共网络地址安全检查。"),
                new(
                    "authorization",
                    "Authorization（可选）",
                    "password",
                    false,
                    true,
                    null,
                    "例如 Bearer token；不会回显。")
            ])
    ];

    private readonly IReadOnlyDictionary<string, INotificationProvider> _implementations;
    private readonly IReadOnlyList<NotificationProviderDescriptor> _providers;

    /// <summary>Initializes the catalog from registered implementations.</summary>
    public NotificationProviderCatalog(IEnumerable<INotificationProvider> implementations)
    {
        _implementations = implementations.ToDictionary(provider => provider.Key, StringComparer.OrdinalIgnoreCase);
        _providers = DeclaredProviders
            .Select(provider => provider with { Implemented = _implementations.ContainsKey(provider.Key) })
            .ToArray();
    }

    /// <inheritdoc />
    public IReadOnlyList<NotificationProviderDescriptor> GetAll() => _providers;

    /// <inheritdoc />
    public bool TryGet(string key, out INotificationProvider? provider) =>
        _implementations.TryGetValue(key, out provider);
}
